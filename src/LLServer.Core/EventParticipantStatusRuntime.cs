#if LANCER_NEXUS_CLUSTER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;
using LibreLancer;
using LibreLancer.Server;

namespace LLServer;

/// <summary>Reports event presence only from live Gateway leases and the assigned Events roster.</summary>
internal sealed class EventParticipantStatusRuntime : IAsyncDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly GameServer server;
    private readonly string instanceId;
    private readonly Uri eventsBaseUri;
    private readonly HttpClient http;
    private readonly CancellationTokenSource cancellation = new();
    private Task? worker;

    public EventParticipantStatusRuntime(GameServer server, string instanceId, string? eventsUrl,
        string? instanceKey, HttpMessageHandler? handler = null)
    {
        this.server = server ?? throw new ArgumentNullException(nameof(server));
        this.instanceId = instanceId;
        if (!AdminQuery.ValidIdentifier(instanceId))
            throw new InvalidOperationException("Events integration requires a valid instance ID.");
        if (!Uri.TryCreate(eventsUrl, UriKind.Absolute, out var parsedUri) ||
            (parsedUri.Scheme != Uri.UriSchemeHttps &&
             !(parsedUri.Scheme == Uri.UriSchemeHttp && parsedUri.IsLoopback)) ||
            !string.IsNullOrEmpty(parsedUri.UserInfo) || !string.IsNullOrEmpty(parsedUri.Query) ||
            !string.IsNullOrEmpty(parsedUri.Fragment))
            throw new InvalidOperationException("Events integration requires a private HTTPS Events URL.");
        if (string.IsNullOrWhiteSpace(instanceKey) || System.Text.Encoding.UTF8.GetByteCount(instanceKey) < 32)
            throw new InvalidOperationException("Events integration requires LANCER_NEXUS_EVENTS_INSTANCE_KEY with at least 32 UTF-8 bytes.");

        var baseText = parsedUri.AbsoluteUri.EndsWith('/') ? parsedUri.AbsoluteUri : parsedUri.AbsoluteUri + "/";
        eventsBaseUri = new Uri(baseText, UriKind.Absolute);
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false },
            disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public void Start() => worker = Task.Run(() => RunAsync(cancellation.Token));

    public async ValueTask DisposeAsync()
    {
        cancellation.Cancel();
        if (worker is not null)
        {
            try { await worker.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            worker = null;
        }
        http.Dispose();
        cancellation.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try { await PollOnceAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (Exception error)
            {
                FLLog.Warning("Events", $"Participant presence poll failed ({error.GetType().Name}); retrying.");
            }
            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        var path = $"internal/v1/instances/{Uri.EscapeDataString(instanceId)}/event-assignments";
        using var response = await http.GetAsync(new Uri(eventsBaseUri, path), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var assignments = await response.Content.ReadFromJsonAsync<EventInstanceAssignmentsV1>(JsonOptions,
            cancellationToken).ConfigureAwait(false);
        if (assignments is null || !assignments.IsValid() ||
            !string.Equals(assignments.InstanceId, instanceId, StringComparison.Ordinal))
            throw new InvalidDataException("Events returned an invalid instance assignment snapshot.");

        foreach (var assignment in assignments.Assignments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (assignment.Phase is not (NexusEventPhase.Locked or NexusEventPhase.Running or NexusEventPhase.ResultExport))
                continue;
            await ReportPresentParticipantsAsync(assignment, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReportPresentParticipantsAsync(EventInstanceAssignmentV1 assignment,
        CancellationToken cancellationToken)
    {
        var path = $"internal/v1/events/{Uri.EscapeDataString(assignment.EventId)}/participant-status";
        using var get = await http.GetAsync(new Uri(eventsBaseUri, path), cancellationToken).ConfigureAwait(false);
        get.EnsureSuccessStatusCode();
        var roster = await get.Content.ReadFromJsonAsync<EventParticipantStatusSnapshotV1>(JsonOptions,
            cancellationToken).ConfigureAwait(false);
        if (roster is null || !roster.IsValid() || roster.EventId != assignment.EventId ||
            roster.InstanceId != instanceId || roster.EventRevision != assignment.EventRevision ||
            roster.AssignmentRevision != assignment.ReservationEventRevision)
            throw new InvalidDataException("Events returned a stale or invalid participant roster.");

        var livePlayers = server.AllPlayers.ToArray();
        var now = DateTimeOffset.UtcNow;
        var updates = new List<EventParticipantStatusUpdateV1>();
        foreach (var participant in roster.Participants)
        {
            if (participant.Status is not null) continue;
            var player = livePlayers.FirstOrDefault(candidate =>
                candidate.AccountId == participant.AccountId &&
                candidate.GatewayCharacterId == participant.CharacterId &&
                candidate.Character is not null && candidate.GatewaySessionId != Guid.Empty &&
                candidate.GatewayLeaseVersion > 0 && candidate.GatewayLeaseValidUntilUtc > now &&
                !string.IsNullOrWhiteSpace(candidate.GatewayLeaseToken) && !candidate.TransferInProgress &&
                !candidate.IsShutdownFrozen &&
                string.Equals(candidate.System, assignment.SystemId, StringComparison.OrdinalIgnoreCase));
            if (player is null) continue;
            updates.Add(new EventParticipantStatusUpdateV1
            {
                AccountId = participant.AccountId,
                CharacterId = participant.CharacterId,
                Status = EventParticipantStatusV1.Present
            });
        }
        if (updates.Count == 0) return;

        var report = new EventParticipantStatusReportRequestV1
        {
            RequestId = Guid.NewGuid(),
            CorrelationId = Guid.NewGuid(),
            EventId = assignment.EventId,
            EventRevision = assignment.EventRevision,
            InstanceId = instanceId,
            Participants = updates.ToArray()
        };
        if (!report.IsValid()) throw new InvalidDataException("Refusing to send an invalid participant status report.");
        using var post = await http.PostAsJsonAsync(new Uri(eventsBaseUri, path), report, JsonOptions,
            cancellationToken).ConfigureAwait(false);
        post.EnsureSuccessStatusCode();
        var decision = await post.Content.ReadFromJsonAsync<EventParticipantStatusReportDecisionV1>(JsonOptions,
            cancellationToken).ConfigureAwait(false);
        if (decision is null || !decision.IsValid() || decision.RequestId != report.RequestId ||
            decision.CorrelationId != report.CorrelationId ||
            decision.Status is not (EventParticipantStatusReportStatusV1.Accepted or
                EventParticipantStatusReportStatusV1.AlreadyAccepted))
            throw new InvalidDataException("Events rejected the participant status report.");
    }
}
#endif
