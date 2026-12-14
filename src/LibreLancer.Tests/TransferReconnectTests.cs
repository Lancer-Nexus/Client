using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Client;
using LibreLancer.Net;
using LibreLancer.Net.Protocol;
using LancerNexus.Protocol;
using LiteNetLib;
using Xunit;

namespace LibreLancer.Tests;

public sealed class TransferReconnectTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IntentionalDisconnectPreservesSessionUntilTargetAcceptsOrRejects(bool rejectTarget)
    {
        var sourceListener = new EventBasedNetListener();
        var targetListener = new EventBasedNetListener();
        var source = new NetManager(sourceListener);
        var target = new NetManager(targetListener);
        var connection = new GameNetClient(new ImmediateUiThread());
        var session = new CGameSession(CreateHeadlessGame(), connection);
        var disconnected = false;
        var targetRequested = false;
        var sourceGone = false;
        sourceListener.ConnectionRequestEvent += request => request.Accept();
        sourceListener.PeerConnectedEvent += SendLogin;
        sourceListener.PeerDisconnectedEvent += (_, _) => sourceGone = true;
        targetListener.ConnectionRequestEvent += request =>
        {
            targetRequested = true;
            if (rejectTarget)
                request.Reject();
            else
                request.Accept();
        };
        targetListener.PeerConnectedEvent += SendLogin;
        connection.Disconnected += _ => disconnected = true;
        Assert.True(source.Start(0));
        Assert.True(target.Start(0));
        connection.Start();
        try
        {
            connection.Connect(new IPEndPoint(IPAddress.Loopback, source.LocalPort));
            await PumpUntil(() => connection.Connected, source, target);
            // Let the ordered login acknowledgement arrive before starting the handoff.
            await Task.Delay(100);
            Assert.False(session.Update());

            connection.ReconnectWithTransferTicket($"127.0.0.1:{target.LocalPort}", "test-transfer-ticket");
            await PumpUntil(() => sourceGone && !connection.Connected, source);
            Assert.True(connection.IsTransferReconnecting);
            // The old code shut down networking and opened LuaMenu during this gap.
            Assert.False(session.Update());
            Assert.False(disconnected);

            await PumpUntil(() => targetRequested && !connection.IsTransferReconnecting, source, target);
            Assert.Equal(rejectTarget, disconnected);
            Assert.Equal(!rejectTarget, connection.Connected);
        }
        finally
        {
            connection.Shutdown();
            source.Stop();
            target.Stop();
        }
    }

    [Fact]
    public async Task FailedTransferReconnectToOfflineTargetReportsDisconnect()
    {
        var sourceListener = new EventBasedNetListener();
        var source = new NetManager(sourceListener);
        var target = new NetManager(new EventBasedNetListener());
        var connection = new GameNetClient(new ImmediateUiThread());
        var disconnected = false;
        var returnedToMenu = false;
        var session = new CGameSession(CreateHeadlessGame(), connection,
            uri => new NexusGatewayLogin(uri, AppContext.BaseDirectory, new HttpClientHandler { AllowAutoRedirect = false }),
            static (_, _) => Task.CompletedTask,
            () => returnedToMenu = true);
        connection.Disconnected += _ => disconnected = true;
        sourceListener.ConnectionRequestEvent += request => request.Accept();
        sourceListener.PeerConnectedEvent += SendLogin;

        Assert.True(target.Start(0));
        var offlineTargetPort = target.LocalPort;
        target.Stop();
        Assert.True(source.Start(0));
        connection.Start();
        try
        {
            connection.Connect(new IPEndPoint(IPAddress.Loopback, source.LocalPort));
            await PumpUntil(() => connection.Connected, source);
            await Task.Delay(100);

            connection.ReconnectWithTransferTicket($"127.0.0.1:{offlineTargetPort}", "test-transfer-ticket");
            await PumpUntil(() => disconnected && !connection.IsTransferReconnecting, source);

            Assert.False(connection.Connected);
            Assert.False(connection.IsTransferReconnecting);
            Assert.True(session.Update());
            Assert.True(returnedToMenu);
        }
        finally
        {
            connection.Shutdown();
            source.Stop();
        }
    }

    [Fact]
    public async Task ChatPollerResumesSavedCursorsAfterTransferReconnect()
    {
        var sourceListener = new EventBasedNetListener();
        var targetListener = new EventBasedNetListener();
        var source = new NetManager(sourceListener);
        var target = new NetManager(targetListener);
        using var gatewayHandler = new ChatReadHandler();
        var connection = new GameNetClient(new ImmediateUiThread())
        {
            ClusterGatewayUrl = "https://gateway.example.test",
            ClusterAccessToken = "test-access",
            ClusterSessionId = Guid.NewGuid(),
            ClusterAccountId = Guid.NewGuid(),
            ClusterCharacterId = 19001,
            ClusterMmorpgChatEnabled = true
        };
        var session = new CGameSession(CreateHeadlessGame(), connection,
            uri => new NexusGatewayLogin(uri, AppContext.BaseDirectory, gatewayHandler),
            static (_, _) => Task.CompletedTask);
        var targetRequested = false;
        sourceListener.ConnectionRequestEvent += request => request.Accept();
        sourceListener.PeerConnectedEvent += SendLogin;
        targetListener.ConnectionRequestEvent += request =>
        {
            targetRequested = true;
            request.Accept();
        };
        targetListener.PeerConnectedEvent += SendLogin;
        Assert.True(source.Start(0));
        Assert.True(target.Start(0));
        connection.Start();
        try
        {
            connection.Connect(new IPEndPoint(IPAddress.Loopback, source.LocalPort));
            await PumpUntil(() => connection.Connected, source, target);
            await Task.Delay(100);
            session.StartGatewayChat();

            var firstRead = await gatewayHandler.FirstRead.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.All(firstRead.Channels, cursor => Assert.Equal("0-0", cursor.Cursor));

            connection.ReconnectWithTransferTicket($"127.0.0.1:{target.LocalPort}", "test-transfer-ticket");
            await PumpUntil(() => targetRequested && connection.Connected && !connection.IsTransferReconnecting,
                source, target);
            var resumedRead = await gatewayHandler.SecondRead.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal("100-0", Assert.Single(resumedRead.Channels,
                cursor => cursor.Channel == ChatChannelKindV1.World).Cursor);
            Assert.Equal("100-0", Assert.Single(resumedRead.Channels,
                cursor => cursor.Channel == ChatChannelKindV1.Whisper).Cursor);
            var resumedRegion = Assert.Single(resumedRead.Channels,
                cursor => cursor.Channel == ChatChannelKindV1.Region);
            Assert.Equal("100-0", resumedRegion.Cursor);
            Assert.Equal("li01", resumedRegion.ScopeId);
        }
        finally
        {
            session.OnExit();
            if (session.GatewayChatTask is { } chatTask)
            {
                try { await chatTask.WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (OperationCanceledException) { }
            }
            source.Stop();
            target.Stop();
        }
    }

    private static void SendLogin(NetPeer peer)
    {
        var packet = new PacketWriter();
        Packets.Write(packet, new LoginSuccessPacket());
        peer.Send(packet, DeliveryMethod.ReliableOrdered);
    }

    private static FreelancerGame CreateHeadlessGame()
    {
        var game = (FreelancerGame)RuntimeHelpers.GetUninitializedObject(typeof(FreelancerGame));
        typeof(FreelancerGame).GetField("_cfg", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(game, new GameConfig());
        return game;
    }

    private sealed class ChatReadHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<ChatReadRequestV1> requests = new();
        public TaskCompletionSource<ChatReadRequestV1> FirstRead { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ChatReadRequestV1> SecondRead { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal("/api/v1/chat/read", request.RequestUri!.AbsolutePath);
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var read = JsonSerializer.Deserialize<ChatReadRequestV1>(body,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            requests.Enqueue(read);
            var count = requests.Count;
            if (count == 1) FirstRead.TrySetResult(read);
            if (count == 2) SecondRead.TrySetResult(read);
            var response = new ChatReadResultV1
            {
                CorrelationId = read.CorrelationId,
                Accepted = true,
                ReasonCode = "read",
                Cursors = read.Channels.Select(cursor => new ChatChannelCursorV1
                {
                    Channel = cursor.Channel,
                    Cursor = "100-0",
                    ScopeId = cursor.Channel == ChatChannelKindV1.Region ? "li01" : null
                }).ToArray()
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
        }
    }

    private static async Task PumpUntil(Func<bool> complete, params NetManager[] servers)
    {
        var elapsed = Stopwatch.StartNew();
        while (!complete())
        {
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(10), "UDP test timed out");
            foreach (var server in servers)
                server.PollEvents();
            await Task.Delay(5);
        }
    }

    private sealed class ImmediateUiThread : IUIThread
    {
        public void QueueUIThread(Action work) => work();
    }
}
