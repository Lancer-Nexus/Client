#if LANCER_NEXUS_FLHOOKCOMPAT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using LancerNexus.FlhookCompat;
using LancerNexus.FlhookCompat.Hosting;
using LibreLancer;
using LibreLancer.Server;

namespace LLServer;

/// <summary>Optional bridge from authenticated local LLServer events to trusted managed plugins.</summary>
internal sealed class FlHookCompatRuntime : IAsyncDisposable
{
    private static readonly Version HostApiVersion = new(1, 2, 0);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ServerConfig config;
    private readonly string basePath;
    private readonly FlHookCompatServerEventHub eventHub;
    private CoordinatorFlHookEventPublisher? clusterEventPublisher;
    private DurableFlHookEventCapture? durableCapture;
    private readonly object captureSync = new();
    private readonly Channel<FlHookCompatServerEvent> pending = Channel.CreateBounded<FlHookCompatServerEvent>(new BoundedChannelOptions(4096)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false
    });
    private readonly List<LoadedManagedPlugin> plugins = [];
    private Task? dispatcher;
    private int pluginDispatchOverflowLogged;

    public bool ClusterEventCaptureReady => !config.FlHookCompatClusterEventsEnabled ||
        dispatcher is { IsCompleted: false } && durableCapture?.IsReady == true;

    public FlHookCompatRuntime(ServerConfig config, string basePath, string instanceId)
    {
        this.config = config;
        this.basePath = basePath;
        string? durableOutboxPath = null;
        if (config.FlHookCompatClusterEventsEnabled)
        {
            durableOutboxPath = Path.GetFullPath(config.FlHookCompatEventOutboxFile ??
                Path.Combine(Path.GetDirectoryName(Path.GetFullPath(config.DatabasePath, basePath))!,
                    "flhook-events.outbox.jsonl"), basePath);
        }
        eventHub = new FlHookCompatServerEventHub(instanceId, durableJournalPath: durableOutboxPath);
    }

    public async Task StartAsync()
    {
        if (config.FlHookCompatPluginIds is null || config.FlHookCompatApprovedCapabilities is null ||
            config.FlHookCompatPluginIds.Distinct(StringComparer.Ordinal).Count() != config.FlHookCompatPluginIds.Length ||
            config.FlHookCompatApprovedCapabilities.Distinct(StringComparer.Ordinal).Count() != config.FlHookCompatApprovedCapabilities.Length)
            throw new InvalidOperationException("FLHookCompat plugin assignments and capabilities must be unique lists.");

        dispatcher = Task.Run(DispatchAsync);
        if (config.FlHookCompatClusterEventsEnabled)
            durableCapture = new DurableFlHookEventCapture(eventHub, PublishPluginNotification, exception =>
                FLLog.Error("FLHookCompat", $"Could not record a server event durably; cluster readiness is false: {exception.Message}"));

        if (config.FlHookCompatClusterEventsEnabled)
        {
            if (!OperatingSystem.IsLinux())
                throw new PlatformNotSupportedException("Coordinator FLHook event publishing currently requires Linux QUIC support.");
            if (config.CoordinatorQuicEndpoint is null ||
                !IPEndPoint.TryParse(config.CoordinatorQuicEndpoint, out var coordinatorEndPoint) ||
                string.IsNullOrWhiteSpace(config.CoordinatorQuicServerName) ||
                string.IsNullOrWhiteSpace(config.ClusterAgentNodeId) ||
                string.IsNullOrWhiteSpace(config.CoordinatorQuicClientCertificate) ||
                string.IsNullOrWhiteSpace(config.CoordinatorQuicCaCertificate))
                throw new InvalidOperationException("FLHook cluster events require CoordinatorQuicEndpoint, CoordinatorQuicServerName, ClusterAgentNodeId, CoordinatorQuicClientCertificate and CoordinatorQuicCaCertificate.");

            var certificatePath = Path.GetFullPath(config.CoordinatorQuicClientCertificate, basePath);
            var caPath = Path.GetFullPath(config.CoordinatorQuicCaCertificate, basePath);
            if (!File.Exists(certificatePath) || !File.Exists(caPath))
                throw new FileNotFoundException("FLHook cluster event certificate or Coordinator CA file was not found.");
            var cursorPath = Path.GetFullPath(config.FlHookCompatEventCursorFile ??
                Path.Combine(Path.GetDirectoryName(Path.GetFullPath(config.DatabasePath, basePath))!, "flhook-events.cursor.json"), basePath);
            clusterEventPublisher = new CoordinatorFlHookEventPublisher(eventHub,
                new CoordinatorFlHookEventPublisher.Settings(coordinatorEndPoint!, config.CoordinatorQuicServerName,
                    config.ClusterAgentNodeId, eventHub.InstanceId, certificatePath,
                    Environment.GetEnvironmentVariable("LANCER_NEXUS_COORDINATOR_QUIC_CLIENT_CERT_PASSWORD"),
                    caPath, cursorPath));
            clusterEventPublisher.Start();
        }

        var pluginRoot = Path.GetFullPath(config.FlHookCompatDirectory, basePath);
        var trustRootPath = Path.GetFullPath(config.FlHookCompatTrustRootFile ?? Path.Combine(config.FlHookCompatDirectory, "trust-root.json"), basePath);
        var trustRoot = JsonSerializer.Deserialize<FlHookCompatTrustRoot>(await File.ReadAllTextAsync(trustRootPath), JsonOptions)
            ?? throw new InvalidDataException("FLHookCompat trust root is empty.");
        var assignedPlugins = new HashSet<string>(config.FlHookCompatPluginIds, StringComparer.Ordinal);
        var approvedCapabilities = new HashSet<string>(config.FlHookCompatApprovedCapabilities, StringComparer.Ordinal);
        foreach (var pluginId in config.FlHookCompatPluginIds)
        {
            if (!IsSafeDirectoryName(pluginId))
                throw new InvalidDataException("FLHookCompat plugin assignment contains an unsafe plugin ID.");
            var directory = Path.GetFullPath(pluginId, pluginRoot);
            EnsureUnderDirectory(pluginRoot, directory);
            var envelopePath = Path.Combine(directory, "manifest-envelope.json");
            var envelope = JsonSerializer.Deserialize<FlHookCompatSignedManifest>(
                await File.ReadAllTextAsync(envelopePath), JsonOptions)
                ?? throw new InvalidDataException($"FLHookCompat manifest for {pluginId} is empty.");
            var manifest = ReadDeclaredManifest(envelope);
            if (!string.Equals(manifest.PluginId, pluginId, StringComparison.Ordinal))
                throw new InvalidDataException($"FLHookCompat manifest identity does not match its assigned directory: {pluginId}.");

            var packagePath = Path.Combine(directory, "plugin.dll");
            var configurationPath = Path.Combine(directory, "configuration.json");
            var configuration = File.Exists(configurationPath)
                ? await File.ReadAllTextAsync(configurationPath)
                : "{}";
            if (System.Text.Encoding.UTF8.GetByteCount(configuration) > 64 * 1024)
                throw new InvalidDataException($"FLHookCompat configuration for {pluginId} exceeds 64 KiB.");

            await using var package = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var loaded = await ManagedPluginLoader.LoadAsync(envelope, trustRoot, package, HostApiVersion,
                RuntimeInformation.RuntimeIdentifier, approvedCapabilities, assignedPlugins, pluginModeEnabled: true,
                api: new PluginApi(eventHub), configurationJson: configuration);
            plugins.Add(loaded);
            FLLog.Info("FLHookCompat", $"Loaded assigned managed plugin {loaded.Manifest.PluginId} ({loaded.Manifest.PluginVersion}).");
        }
    }

    /// <summary>Captures stable identifiers; durable disk writes and plugin callbacks run on workers.</summary>
    public void TryPublish(ServerEvent serverEvent)
    {
        var pendingEvent = ConvertEvent(serverEvent);
        if (pendingEvent is null) return;
        lock (captureSync)
        {
            if (config.FlHookCompatClusterEventsEnabled)
            {
                if (durableCapture is null || durableCapture.IsFailed) return;
                try { durableCapture.Enqueue(pendingEvent.Kind, pendingEvent.PlayerId, pendingEvent.SystemId, pendingEvent.CharacterId); }
                catch (Exception exception) when (exception is not StackOverflowException and not OutOfMemoryException)
                {
                    if (!durableCapture.IsFailed)
                        FLLog.Error("FLHookCompat", $"Could not queue a server event; cluster readiness is false: {exception.Message}");
                }
                return;
            }

            try
            {
                var recorded = eventHub.Record(pendingEvent.Kind, pendingEvent.PlayerId,
                    pendingEvent.SystemId, pendingEvent.CharacterId);
                PublishPluginNotification(recorded);
            }
            catch (Exception exception) when (exception is not StackOverflowException and not OutOfMemoryException)
            {
                FLLog.Error("FLHookCompat", $"Could not record a local server event: {exception.Message}");
            }
        }
    }

    private static PendingEvent? ConvertEvent(ServerEvent serverEvent)
    {
        Player? player;
        FlHookCompatServerEventKind kind;
        string? systemId = null;
        long? characterId = null;
        switch (serverEvent.Type)
        {
            case ServerEventType.PlayerConnected:
                player = serverEvent.GetPayload<PlayerConnectedEventPayload>().ConnectedPlayer;
                kind = FlHookCompatServerEventKind.PlayerConnected;
                break;
            case ServerEventType.PlayerDisconnected:
                player = serverEvent.GetPayload<PlayerDisconnectedEventPayload>().DisconnectedPlayer;
                kind = FlHookCompatServerEventKind.PlayerDisconnected;
                break;
            case ServerEventType.CharacterConnected:
                player = serverEvent.GetPayload<CharacterConnectedEventPayload>().ConnectedCharacter;
                kind = FlHookCompatServerEventKind.CharacterConnected;
                characterId = player.StableCharacterId;
                break;
            case ServerEventType.CharacterDisconnected:
                player = serverEvent.GetPayload<CharacterDisconnectedEventPayload>().DisconnectedCharacter;
                kind = FlHookCompatServerEventKind.CharacterDisconnected;
                characterId = player.StableCharacterId;
                break;
            case ServerEventType.PlayerSystemChanged:
                var changed = serverEvent.GetPayload<PlayerSystemChangedEventPayload>();
                player = changed.ChangedPlayer;
                kind = FlHookCompatServerEventKind.PlayerSystemChanged;
                systemId = changed.SystemId.ToLowerInvariant();
                break;
            default:
                return null;
        }

        if (player.AccountId == Guid.Empty || player.GatewaySessionId == Guid.Empty ||
            (kind is FlHookCompatServerEventKind.CharacterConnected or FlHookCompatServerEventKind.CharacterDisconnected &&
                characterId is not > 0))
            return null;
        return new PendingEvent(kind, player.AccountId.ToString("N"), systemId, characterId);
    }

    private async Task DispatchAsync()
    {
        await foreach (var item in pending.Reader.ReadAllAsync())
        {
            var failures = eventHub.DispatchRecorded(item);
            foreach (var failure in failures)
                FLLog.Error("FLHookCompat", $"Plugin event handler failed: {failure.Message}");
        }
    }

    private void PublishPluginNotification(FlHookCompatServerEvent recorded)
    {
        if (!pending.Writer.TryWrite(recorded) && Interlocked.Exchange(ref pluginDispatchOverflowLogged, 1) == 0)
            FLLog.Warning("FLHookCompat", "Plugin notification queue is full; local callbacks may be skipped. The cluster event was already recorded.");
    }

    public async ValueTask DisposeAsync()
    {
        if (durableCapture is not null)
        {
            try { await durableCapture.DisposeAsync(); }
            catch (Exception exception) { FLLog.Error("FLHookCompat", $"Event capture worker stopped: {exception.Message}"); }
            durableCapture = null;
        }
        pending.Writer.TryComplete();
        if (dispatcher is not null)
        {
            try { await dispatcher; }
            catch (Exception exception) { FLLog.Error("FLHookCompat", $"Event dispatcher stopped: {exception.Message}"); }
            dispatcher = null;
        }
        if (clusterEventPublisher is not null)
        {
            try
            {
                if (OperatingSystem.IsLinux())
                    await clusterEventPublisher.DisposeAsync();
            }
            catch (Exception exception) { FLLog.Error("FLHookCompat", $"Coordinator event publisher stopped: {exception.Message}"); }
            clusterEventPublisher = null;
        }
        for (var i = plugins.Count - 1; i >= 0; i--)
        {
            try { await plugins[i].DisposeAsync(); }
            catch (Exception exception) { FLLog.Error("FLHookCompat", $"Plugin shutdown failed: {exception.Message}"); }
        }
        plugins.Clear();
        eventHub.Dispose();
    }

    private static FlHookCompatManifest ReadDeclaredManifest(FlHookCompatSignedManifest envelope)
    {
        try
        {
            var payload = Convert.FromBase64String(envelope.Payload);
            return JsonSerializer.Deserialize<FlHookCompatManifest>(payload, JsonOptions)
                ?? throw new InvalidDataException("FLHookCompat manifest payload is empty.");
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("FLHookCompat manifest payload is not base64.", exception);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("FLHookCompat manifest payload is invalid JSON.", exception);
        }
    }

    private static bool IsSafeDirectoryName(string value) => value is { Length: > 0 and <= 128 } &&
        value is not "." and not ".." && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    private static void EnsureUnderDirectory(string root, string path)
    {
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("FLHookCompat plugin path escaped its configured directory.");
    }

    private sealed record PendingEvent(FlHookCompatServerEventKind Kind, string PlayerId, string? SystemId, long? CharacterId);

    private sealed class PluginApi(FlHookCompatServerEventHub events) : IFlHookCompatApi
    {
        public IPluginLogger Logger { get; } = new PluginLogger();
        public JsonDocument EmptyConfiguration { get; } = JsonDocument.Parse("{}");
        public JsonElement Configuration => EmptyConfiguration.RootElement;
        public IFlHookCompatServerEvents? ServerEvents { get; } = events;
    }

    private sealed class PluginLogger : IPluginLogger
    {
        public void Information(string eventName, string message) => FLLog.Info("FLHookCompat/" + eventName, message);
        public void Warning(string eventName, string message) => FLLog.Warning("FLHookCompat/" + eventName, message);
        public void Error(string eventName, string message) => FLLog.Error("FLHookCompat/" + eventName, message);
    }
}

internal sealed class DurableFlHookEventCapture : IAsyncDisposable
{
    private const int DefaultCapacity = 4096;
    private const int DefaultReadyBacklog = 3072;
    private readonly Channel<CapturedEvent> queue;
    private readonly FlHookCompatServerEventHub eventHub;
    private readonly Action<FlHookCompatServerEvent> onRecorded;
    private readonly Action<Exception> onFailure;
    private readonly int readyBacklog;
    private readonly Task worker;
    private int failed;

    internal DurableFlHookEventCapture(FlHookCompatServerEventHub eventHub,
        Action<FlHookCompatServerEvent> onRecorded, Action<Exception> onFailure,
        int capacity = DefaultCapacity, int? readyBacklog = null)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.eventHub = eventHub ?? throw new ArgumentNullException(nameof(eventHub));
        this.onRecorded = onRecorded ?? throw new ArgumentNullException(nameof(onRecorded));
        this.onFailure = onFailure ?? throw new ArgumentNullException(nameof(onFailure));
        this.readyBacklog = Math.Clamp(readyBacklog ?? Math.Min(DefaultReadyBacklog, Math.Max(1, capacity * 3 / 4)), 1, capacity);
        queue = Channel.CreateBounded<CapturedEvent>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        worker = Task.Run(ProcessAsync);
    }

    internal bool IsReady => worker is { IsCompleted: false } && Volatile.Read(ref failed) == 0 &&
        queue.Reader.Count < readyBacklog;
    internal bool IsFailed => Volatile.Read(ref failed) != 0;

    internal void Enqueue(FlHookCompatServerEventKind kind, string playerId, string? systemId, long? characterId)
    {
        if (Volatile.Read(ref failed) != 0)
            throw new IOException("The durable FLHook event capture worker has failed.");
        if (queue.Writer.TryWrite(new CapturedEvent(kind, playerId, systemId, characterId))) return;

        var overflow = new IOException("The bounded FLHook event capture queue is full; capture has failed closed.");
        Fail(overflow);
        throw overflow;
    }

    private async Task ProcessAsync()
    {
        try
        {
            await foreach (var item in queue.Reader.ReadAllAsync())
            {
                var recorded = eventHub.Record(item.Kind, item.PlayerId, item.SystemId, item.CharacterId);
                try { onRecorded(recorded); }
                catch (Exception exception) when (exception is not StackOverflowException and not OutOfMemoryException)
                { onFailure(exception); }
            }
        }
        catch (Exception exception) when (exception is not StackOverflowException and not OutOfMemoryException)
        {
            Fail(exception);
        }
    }

    private void Fail(Exception exception)
    {
        if (Interlocked.Exchange(ref failed, 1) != 0) return;
        queue.Writer.TryComplete(exception);
        try { onFailure(exception); }
        catch (Exception callbackError) when (callbackError is not StackOverflowException and not OutOfMemoryException) { }
    }

    public async ValueTask DisposeAsync()
    {
        queue.Writer.TryComplete();
        await worker.ConfigureAwait(false);
    }

    private sealed record CapturedEvent(FlHookCompatServerEventKind Kind, string PlayerId,
        string? SystemId, long? CharacterId);
}
#endif
