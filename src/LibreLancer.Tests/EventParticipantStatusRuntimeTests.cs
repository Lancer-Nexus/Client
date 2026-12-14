#if LANCER_NEXUS_CLUSTER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;
using LibreLancer.Data.IO;
using LibreLancer.Net;
using LibreLancer.Server;
using LLServer;
using Xunit;

namespace LibreLancer.Tests;

public sealed class EventParticipantStatusRuntimeTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task PollReportsOnlyRosterParticipantsWithAnActiveLeaseInTheAssignedSystem()
    {
        var instanceId = "event-instance-1";
        var activeAccount = Guid.NewGuid();
        var expiredAccount = Guid.NewGuid();
        var wrongSystemAccount = Guid.NewGuid();
        var activeCharacter = 501L;
        var expiredCharacter = 502L;
        var wrongSystemCharacter = 503L;
        var handler = new EventsHandler(instanceId, (activeAccount, activeCharacter), (expiredAccount, expiredCharacter),
            (wrongSystemAccount, wrongSystemCharacter));
        var server = CreateServer();
        server.ConnectedPlayers.Add(CreatePlayer(server, activeAccount, activeCharacter, "li01", DateTimeOffset.UtcNow.AddMinutes(1)));
        server.ConnectedPlayers.Add(CreatePlayer(server, expiredAccount, expiredCharacter, "li01", DateTimeOffset.UtcNow.AddMinutes(-1)));
        server.ConnectedPlayers.Add(CreatePlayer(server, wrongSystemAccount, wrongSystemCharacter, "li02", DateTimeOffset.UtcNow.AddMinutes(1)));
        await using var runtime = new EventParticipantStatusRuntime(server, instanceId,
            "http://127.0.0.1:8085/events", new string('k', 40), handler);

        await runtime.PollOnceAsync(CancellationToken.None);

        Assert.Equal(2, handler.GetCount);
        Assert.Equal(1, handler.PostCount);
        Assert.Equal("Bearer " + new string('k', 40), handler.Authorization);
        var report = Assert.IsType<EventParticipantStatusReportRequestV1>(handler.Report);
        Assert.Equal(instanceId, report.InstanceId);
        var participant = Assert.Single(report.Participants);
        Assert.Equal(activeAccount, participant.AccountId);
        Assert.Equal(activeCharacter, participant.CharacterId);
        Assert.Equal(EventParticipantStatusV1.Present, participant.Status);
    }

    [Fact]
    public async Task PollDoesNotReportPlayerWithoutLeaseToken()
    {
        var instanceId = "event-instance-1";
        var missingToken = (Guid.NewGuid(), 703L);
        var handler = new EventsHandler(instanceId, missingToken);
        var server = CreateServer();
        var missingTokenPlayer = CreatePlayer(server, missingToken.Item1, missingToken.Item2, "li01",
            DateTimeOffset.UtcNow.AddMinutes(1));
        missingTokenPlayer.GatewayLeaseToken = null;
        server.ConnectedPlayers.Add(missingTokenPlayer);
        await using var runtime = new EventParticipantStatusRuntime(server, instanceId,
            "http://127.0.0.1:8085/events", new string('k', 40), handler);

        await runtime.PollOnceAsync(CancellationToken.None);

        Assert.Equal(2, handler.GetCount);
        Assert.Equal(0, handler.PostCount);
    }

    [Fact]
    public async Task PollRejectsStaleParticipantRosterBeforeReporting()
    {
        var instanceId = "event-instance-1";
        var handler = new EventsHandler(instanceId, (Guid.NewGuid(), 601)) { RosterEventRevision = 8 };
        await using var runtime = new EventParticipantStatusRuntime(CreateServer(), instanceId,
            "http://127.0.0.1:8085/events", new string('k', 40), handler);

        await Assert.ThrowsAsync<InvalidDataException>(() => runtime.PollOnceAsync(CancellationToken.None));

        Assert.Equal(2, handler.GetCount);
        Assert.Equal(0, handler.PostCount);
    }

    [Fact]
    public void ConstructorRejectsShortInstanceKeysAndNonPrivateHttpUrls()
    {
        var server = CreateServer();
        Assert.Throws<InvalidOperationException>(() => new EventParticipantStatusRuntime(server,
            "event-instance-1", "https://events.example", "too-short"));
        Assert.Throws<InvalidOperationException>(() => new EventParticipantStatusRuntime(server,
            "event-instance-1", "http://events.example", new string('k', 40)));
    }

    private static GameServer CreateServer() => new(new FileSystem(new EmptyFileSystem()));

    private static Player CreatePlayer(GameServer server, Guid accountId, long characterId, string system,
        DateTimeOffset leaseValidUntilUtc)
    {
        var player = new Player(new LocalPacketClient(), server, accountId)
        {
            Character = new NetCharacter(),
            System = system,
            GatewaySessionId = Guid.NewGuid(),
            GatewayCharacterId = characterId,
            GatewayLeaseToken = "lease-token",
            GatewayLeaseVersion = 3,
            GatewayLeaseValidUntilUtc = leaseValidUntilUtc
        };
        return player;
    }

    private sealed class EventsHandler : HttpMessageHandler
    {
        private readonly EventInstanceAssignmentsV1 assignments;
        private readonly EventParticipantStatusSnapshotV1 roster;
        public int GetCount { get; private set; }
        public int PostCount { get; private set; }
        public string? Authorization { get; private set; }
        public EventParticipantStatusReportRequestV1? Report { get; private set; }
        public long RosterEventRevision { get; set; } = 7;

        public EventsHandler(string instanceId, params (Guid AccountId, long CharacterId)[] participants)
        {
            assignments = new EventInstanceAssignmentsV1
            {
                InstanceId = instanceId,
                Assignments = [new EventInstanceAssignmentV1
                {
                    EventId = "arena-2026", EventRevision = 7, Phase = NexusEventPhase.Running,
                    ReservationId = Guid.NewGuid(), SystemId = "li01", Endpoint = "127.0.0.1:26000",
                    StartsUtc = DateTimeOffset.UtcNow.AddMinutes(-1), EndsUtc = DateTimeOffset.UtcNow.AddMinutes(5),
                    ReservedCapacity = 8, ReservationEventRevision = 4
                }]
            };
            roster = new EventParticipantStatusSnapshotV1
            {
                EventId = "arena-2026", EventRevision = 7, AssignmentRevision = 4, InstanceId = instanceId,
                Participants = participants.Select(p => new EventParticipantStatusSnapshotEntryV1
                {
                    AccountId = p.AccountId, CharacterId = p.CharacterId
                }).ToArray()
            };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.EndsWith("event-assignments"))
            {
                GetCount++;
                return Json(assignments);
            }
            if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.EndsWith("participant-status"))
            {
                GetCount++;
                return Json(roster with { EventRevision = RosterEventRevision });
            }
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("participant-status"))
            {
                PostCount++;
                Report = await request.Content!.ReadFromJsonAsync<EventParticipantStatusReportRequestV1>(JsonOptions,
                    cancellationToken);
                return Json(new EventParticipantStatusReportDecisionV1
                {
                    RequestId = Report!.RequestId, CorrelationId = Report.CorrelationId,
                    Status = EventParticipantStatusReportStatusV1.Accepted
                });
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(value, options: JsonOptions)
        };
    }

    private sealed class EmptyFileSystem : BaseFileSystemProvider
    {
        public EmptyFileSystem() => Refresh();
        public override void Refresh()
        {
            Root = new VfsDirectory();
            var exe = new VfsDirectory { Name = "EXE", Parent = Root };
            Root.Items["EXE"] = exe;
            exe.Items.Add("freelancer.ini", new EmptyFile { Name = "freelancer.ini" });
        }

        private sealed class EmptyFile : VfsFile
        {
            public override Stream OpenRead() => new MemoryStream();
        }
    }
}
#endif
