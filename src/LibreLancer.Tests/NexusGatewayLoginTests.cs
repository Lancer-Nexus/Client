using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;
using LibreLancer.Net;
using Xunit;

namespace LibreLancer.Tests;

public sealed class NexusGatewayLoginTests
{
    [Fact]
    public async Task SupportedVersionIsSentBeforeCredentials()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.LoginAsync("pilot@example.net", "secret",
                TestContext.Current.CancellationToken);

            Assert.True(result.LoggedIn);
            Assert.False(result.GuildAllianceManagementEnabled);
            Assert.Equal(2, handler.Requests.Count);
            Assert.Equal("/api/v1/client/version", handler.Requests[0].Path);
            Assert.Equal("/api/v1/auth/login", handler.Requests[1].Path);
            Assert.DoesNotContain("secret", handler.Requests[0].Body);
            Assert.Contains("proof", handler.Requests[1].Body);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task GuildAllianceManagementRequiresAnAdvertisedGatewayCapability()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, guildAllianceSupported: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.LoginAsync("pilot@example.net", "secret",
                TestContext.Current.CancellationToken);

            Assert.True(result.LoggedIn);
            Assert.True(result.GuildAllianceManagementEnabled);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task MmorpgChatRequiresAnAdvertisedGatewayCapability()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, chatSupported: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.LoginAsync("pilot@example.net", "secret",
                TestContext.Current.CancellationToken);

            Assert.True(result.LoggedIn);
            Assert.True(result.MmorpgChatEnabled);
            Assert.False(result.GuildAllianceManagementEnabled);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task MissingInstalledMetadataStopsBeforeNetworkAndCredentials()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"nexus-gateway-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            await Assert.ThrowsAsync<ClientVersionMetadataException>(() =>
                client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken));
            Assert.Empty(handler.Requests);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task PlacementUsesSessionAfterHandshakeAndLogin()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.LoginAndPlaceAsync("pilot@example.net", "secret",
                "li01", "eu", TestContext.Current.CancellationToken);

            Assert.True(result.Assigned);
            Assert.Equal("game.example.test:2300", result.GameEndpoint);
            Assert.Equal("join-ticket", result.JoinTicket);
            Assert.Equal("instance-eu-01", result.InstanceId);
            Assert.Equal("li01", result.SystemId);
            Assert.Equal(3, handler.Requests.Count);
            Assert.Equal("/api/v1/placement/request", handler.Requests[2].Path);
            Assert.Contains("\"targetSystem\":\"li01\"", handler.Requests[2].Body);
            Assert.Equal("Bearer access", handler.PlacementAuthorization);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task PlacementCarriesGatewayCharacterSelectedBeforeAssignment()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);

            var result = await client.LoginAndPlaceAsync("pilot@example.net", "secret",
                "li01", "eu", TestContext.Current.CancellationToken, "Pilot");

            Assert.True(result.Assigned);
            Assert.Equal("/api/v1/characters/list", handler.Requests[2].Path);
            Assert.Equal("Bearer access", handler.RosterAuthorization);
            Assert.Equal("/api/v1/placement/request", handler.Requests[3].Path);
            Assert.Contains("\"characterId\":73", handler.Requests[3].Body);
            Assert.Contains("\"targetSystem\":\"character-selection\"", handler.Requests[3].Body);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task PlacementCanWaitForNormalUiCharacterSelection()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var login = await client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken);

            var result = await client.PlaceCharacterAsync(login, "eu", 73,
                TestContext.Current.CancellationToken);

            Assert.True(result.Assigned);
            Assert.Equal(4, handler.Requests.Count);
            Assert.Equal("/api/v1/characters/list", handler.Requests[2].Path);
            Assert.Equal("/api/v1/placement/request", handler.Requests[3].Path);
            Assert.Contains("\"characterId\":73", handler.Requests[3].Body);
            Assert.Contains("\"targetSystem\":\"character-selection\"", handler.Requests[3].Body);
            Assert.Equal("Bearer access", handler.RosterAuthorization);
            Assert.Equal("Bearer access", handler.PlacementAuthorization);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task UiSelectedCharacterMustStillBelongToActiveGatewayRoster()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, includeRosterCharacter: false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var login = await client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken);

            await Assert.ThrowsAsync<InvalidDataException>(() => client.PlaceCharacterAsync(
                login, "eu", 73, TestContext.Current.CancellationToken));

            Assert.Equal("/api/v1/characters/list", handler.Requests[^1].Path);
            Assert.DoesNotContain(handler.Requests, request => request.Path == "/api/v1/placement/request");
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task UiSelectedCharacterRejectsPlacementForDifferentSavedSystem()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, wrongCharacterPlacementSystem: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var login = await client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken);

            await Assert.ThrowsAsync<InvalidDataException>(() => client.PlaceCharacterAsync(
                login, "eu", 73, TestContext.Current.CancellationToken));

            Assert.Equal("/api/v1/placement/request", handler.Requests[^1].Path);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task UnknownCharacterSystemIsRecoveredPersistedAndRefetchedBeforePlacement()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, unknownRosterSystem: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var login = await client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken);

            var result = await client.PlaceCharacterAsync(login, "eu", 73, TestContext.Current.CancellationToken);

            Assert.True(result.Assigned);
            Assert.Equal("Bearer access", handler.RecoveryAuthorization);
            Assert.Equal("/api/v1/characters/list", handler.Requests[2].Path);
            Assert.Equal("/api/v1/characters/system/recover", handler.Requests[3].Path);
            Assert.Contains("\"characterId\":73", handler.Requests[3].Body);
            Assert.Equal("/api/v1/characters/list", handler.Requests[4].Path);
            Assert.Equal("/api/v1/placement/request", handler.Requests[5].Path);
            Assert.Contains("\"characterId\":73", handler.Requests[5].Body);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task DebugCharacterPlacementCanRecoverLegacySystemMetadata()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, unknownRosterSystem: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);

            var result = await client.LoginAndPlaceAsync("pilot@example.net", "secret", "li01", "eu",
                TestContext.Current.CancellationToken, "Pilot");

            Assert.True(result.Assigned);
            Assert.Equal("/api/v1/characters/list", handler.Requests[2].Path);
            Assert.Equal("/api/v1/characters/system/recover", handler.Requests[3].Path);
            Assert.Equal("/api/v1/characters/list", handler.Requests[4].Path);
            Assert.Equal("/api/v1/placement/request", handler.Requests[5].Path);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task UnknownCharacterSystemRecoveryFailureStopsBeforePlacement()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, unknownRosterSystem: true, recoveryFails: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var login = await client.LoginAsync("pilot@example.net", "secret", TestContext.Current.CancellationToken);

            await Assert.ThrowsAsync<InvalidDataException>(() => client.PlaceCharacterAsync(
                login, "eu", 73, TestContext.Current.CancellationToken));

            Assert.DoesNotContain(handler.Requests, request => request.Path == "/api/v1/placement/request");
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task PlacementDoesNotProceedWhenSelectedCharacterIsNotInRoster()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, includeRosterCharacter: false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);

            await Assert.ThrowsAsync<InvalidDataException>(() => client.LoginAndPlaceAsync(
                "pilot@example.net", "secret", "li01", "eu", TestContext.Current.CancellationToken, "Missing"));

            Assert.Equal("/api/v1/characters/list", handler.Requests[^1].Path);
            Assert.DoesNotContain(handler.Requests, request => request.Path == "/api/v1/placement/request");
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task TransferStartUsesBearerSessionAndValidatesPreparedTicket()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var request = new TransferStartRequest
            {
                TransferId = Guid.NewGuid(),
                SessionId = Guid.NewGuid(),
                CharacterId = 42,
                TargetInstanceId = "instance-eu-02",
                TargetSystemId = "li02",
                ExpiresUtc = DateTime.UtcNow.AddMinutes(1),
                IdempotencyKey = Guid.NewGuid().ToString("N")
            };

            var result = await client.StartTransferAsync("access", request, TestContext.Current.CancellationToken);

            Assert.True(result.Prepared.Accepted);
            Assert.Equal(request.TransferId, result.Prepared.TransferId);
            Assert.Equal("transfer-ticket", result.Prepared.TransferTicket);
            Assert.Equal("li02", result.TargetSystemId);
            Assert.Equal("Bearer access", handler.TransferAuthorization);
            Assert.Equal("/api/v1/transfers/start", handler.Requests[^1].Path);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task TransferStartRejectsResponseForDifferentTargetSystem()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, mismatchedTransferTarget: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var request = new TransferStartRequest
            {
                TransferId = Guid.NewGuid(),
                SessionId = Guid.NewGuid(),
                CharacterId = 42,
                TargetInstanceId = "instance-eu-02",
                TargetSystemId = "li02",
                ExpiresUtc = DateTime.UtcNow.AddMinutes(1),
                IdempotencyKey = Guid.NewGuid().ToString("N")
            };

            await Assert.ThrowsAsync<InvalidDataException>(() => client.StartTransferAsync(
                "access", request, TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task RefreshRotatesTokensForTheSameSession()
    {
        var folder = CreateMetadata();
        try
        {
            var sessionId = Guid.NewGuid();
            var handler = new FakeHandler(false);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.RefreshAsync(sessionId, "old-refresh-token", TestContext.Current.CancellationToken);

            Assert.Equal(sessionId, result.SessionId);
            Assert.Equal("new-access", result.AccessToken);
            Assert.Equal("new-refresh", result.RefreshToken);
            Assert.Equal("/api/v1/auth/refresh", handler.Requests[^1].Path);
            Assert.Contains(sessionId.ToString(), handler.Requests[^1].Body);
            Assert.Contains("old-refresh-token", handler.Requests[^1].Body);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task RequiredUpdateStopsBeforeSendingCredentials()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var result = await client.LoginAsync("pilot@example.net", "secret",
                TestContext.Current.CancellationToken);

            Assert.False(result.LoggedIn);
            Assert.Equal(42, result.RequestedExitCode);
            Assert.Single(handler.Requests);
            Assert.DoesNotContain("secret", handler.Requests[0].Body);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task ChatRateLimitHonorsRetryAfterWithoutParsingAnErrorBody()
    {
        var folder = CreateMetadata();
        try
        {
            var handler = new FakeHandler(false, chatRateLimited: true);
            using var client = new NexusGatewayLogin(new Uri("https://gateway.example.test"), folder, handler);
            var request = new ChatReadRequestV1
            {
                CorrelationId = Guid.NewGuid(), AccountId = Guid.NewGuid(), SessionId = Guid.NewGuid(),
                CharacterId = 73,
                Channels = [new ChatChannelCursorV1 { Channel = ChatChannelKindV1.World }]
            };

            var error = await Assert.ThrowsAsync<GatewayRateLimitedException>(() =>
                client.ReadChatAsync("access", request, TestContext.Current.CancellationToken));

            Assert.Equal(TimeSpan.FromSeconds(12), error.RetryAfter);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string CreateMetadata()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"nexus-gateway-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "client-version.json"),
            """{"clientVersion":"1.0.0","buildId":"20260923.1","protocolVersion":1,"dataManifestId":"data-2026-09-22","platform":"linux-x64","channel":"stable","capabilities":["transfer-v1"]}""");
        return folder;
    }

    private sealed class FakeHandler(bool updateRequired, bool mismatchedTransferTarget = false,
        bool includeRosterCharacter = true, bool wrongCharacterPlacementSystem = false,
        bool unknownRosterSystem = false, bool recoveryFails = false,
        bool guildAllianceSupported = false, bool chatSupported = false,
        bool chatRateLimited = false) : HttpMessageHandler
    {
        private bool recoveredSystem;
        public List<(string Path, string Body)> Requests { get; } = [];
        public string? PlacementAuthorization { get; private set; }
        public string? RosterAuthorization { get; private set; }
        public string? RecoveryAuthorization { get; private set; }
        public string? TransferAuthorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/api/v1/capabilities")
            {
                var advertised = new List<string>();
                if (guildAllianceSupported) advertised.Add("guild_alliance_management_v1");
                if (chatSupported) advertised.Add("mmorpg_chat_v1");
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { capabilities = advertised }),
                        Encoding.UTF8, "application/json")
                };
            }
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.AbsolutePath, body));
            if (chatRateLimited && request.RequestUri!.AbsolutePath == "/api/v1/chat/read")
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(
                    TimeSpan.FromSeconds(12));
                return limited;
            }
            var payload = request.RequestUri.AbsolutePath == "/api/v1/client/version"
                ? updateRequired
                    ? """{"status":"update_required","sessionAllowed":false,"serverProtocolVersion":1,"messageKey":"client_update_required"}"""
                    : """{"status":"supported","sessionAllowed":true,"serverProtocolVersion":1,"messageKey":"client_version_supported","handshakeToken":"proof"}"""
                : request.RequestUri.AbsolutePath == "/api/v1/placement/request"
                    ? PlacementPayload(request, body)
                : request.RequestUri.AbsolutePath == "/api/v1/characters/list"
                    ? RosterPayload(request, body)
                : request.RequestUri.AbsolutePath == "/api/v1/characters/system/recover"
                    ? RecoveryPayload(request, body)
                : request.RequestUri.AbsolutePath == "/api/v1/transfers/start"
                    ? TransferPayload(request, body)
                    : request.RequestUri.AbsolutePath == "/api/v1/auth/refresh"
                    ? RefreshPayload(body)
                : JsonSerializer.Serialize(new
                {
                    accessToken = "access", refreshToken = "refresh",
                    accountId = Guid.NewGuid(), sessionId = Guid.NewGuid(),
                    expiresAtUtc = DateTime.UtcNow.AddMinutes(10)
                });
            return new HttpResponseMessage(recoveryFails &&
                request.RequestUri.AbsolutePath == "/api/v1/characters/system/recover"
                    ? HttpStatusCode.Conflict : HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }

        private string RosterPayload(HttpRequestMessage request, string body)
        {
            RosterAuthorization = request.Headers.Authorization?.ToString();
            var correlationId = JsonDocument.Parse(body).RootElement.GetProperty("correlationId").GetGuid();
            return JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                correlationId,
                accepted = true,
                reasonCode = "listed",
                characters = includeRosterCharacter
                    ? new[] { new { characterId = 73L, displayName = "Pilot", systemId = unknownRosterSystem && !recoveredSystem ? null : "li03" } }
                    : Array.Empty<object>()
            });
        }

        private string RecoveryPayload(HttpRequestMessage request, string body)
        {
            RecoveryAuthorization = request.Headers.Authorization?.ToString();
            if (!recoveryFails)
                recoveredSystem = true;
            var json = JsonDocument.Parse(body).RootElement;
            return JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                correlationId = json.GetProperty("correlationId").GetGuid(),
                characterId = json.GetProperty("characterId").GetInt64(),
                accepted = !recoveryFails,
                reasonCode = recoveryFails ? "system_unknown" : "recovered",
                systemId = recoveryFails ? null : "li03"
            });
        }

        private string PlacementPayload(HttpRequestMessage request, string body)
        {
            PlacementAuthorization = request.Headers.Authorization?.ToString();
            var requestBody = JsonDocument.Parse(body).RootElement;
            var requestId = requestBody.GetProperty("requestId").GetGuid();
            var systemId = requestBody.TryGetProperty("characterId", out var characterId) &&
                           characterId.ValueKind != JsonValueKind.Null
                ? wrongCharacterPlacementSystem ? "li01" : "li03"
                : "li01";
            return JsonSerializer.Serialize(new
            {
                decision = new
                {
                    requestId, accepted = true, instanceId = "instance-eu-01", systemId,
                    endpoint = "game.example.test:2300",
                    joinTicket = "join-ticket", expiresUtc = DateTime.UtcNow.AddMinutes(2)
                },
                duplicate = false
            });
        }

        private string TransferPayload(HttpRequestMessage request, string body)
        {
            TransferAuthorization = request.Headers.Authorization?.ToString();
            var transferId = JsonDocument.Parse(body).RootElement.GetProperty("transferId").GetGuid();
            return JsonSerializer.Serialize(new
            {
                prepared = new
                {
                    transferId, accepted = true, transferTicket = "transfer-ticket",
                    expiresUtc = DateTime.UtcNow.AddSeconds(30), reasonCode = "prepared"
                },
                sourceInstanceId = "instance-eu-01",
                targetEndpoint = "game-2.example.test:2300",
                targetInstanceId = "instance-eu-02",
                targetSystemId = mismatchedTransferTarget ? "li99" : "li02",
                leaseVersion = 5,
                duplicate = false
            });
        }

        private static string RefreshPayload(string body)
        {
            var sessionId = JsonDocument.Parse(body).RootElement.GetProperty("sessionId").GetGuid();
            return JsonSerializer.Serialize(new
            {
                accessToken = "new-access", refreshToken = "new-refresh",
                accountId = Guid.NewGuid(), sessionId, expiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            });
        }
    }
}
