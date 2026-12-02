using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;

namespace LibreLancer.Net;

public sealed class ClientVersionMetadataException(string message, Exception innerException)
    : Exception(message, innerException);

public sealed class GatewayRateLimitedException(TimeSpan retryAfter)
    : HttpRequestException("Gateway chat request was rate limited.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed record NexusGatewayLoginResult(
    ClientVersionDecision VersionDecision, string? AccessToken, string? RefreshToken,
    Guid? SessionId, string? GameEndpoint = null, string? JoinTicket = null,
    string? InstanceId = null, string? SystemId = null, Guid? AccountId = null,
    long? CharacterId = null, bool GuildAllianceManagementEnabled = false, bool MmorpgChatEnabled = false,
    bool PartyManagementEnabled = false)
{
    public bool LoggedIn => AccessToken is not null && SessionId.HasValue;
    public bool Assigned => GameEndpoint is not null && JoinTicket is not null;
    public int? RequestedExitCode => VersionDecision.Status is
        ClientVersionStatus.UpdateRequired or ClientVersionStatus.ProtocolUnsupported ? 42 : null;
}

public sealed record NexusGatewayRefreshResult(
    string AccessToken, string RefreshToken, Guid SessionId, DateTime ExpiresAtUtc);

/// <summary>
/// The account already holds a live Gateway session on another instance. Only one
/// instance per account may run, so the login is rejected with HTTP 409.
/// </summary>
public sealed class AccountAlreadyInSessionException()
    : Exception("This account is already signed in on another instance. Close that client and try again.");

public sealed class NexusGatewayLogin : IDisposable
{
    private readonly HttpClient http;
    private readonly Uri gateway;
    private readonly string installDirectory;

    public NexusGatewayLogin(Uri gateway)
        : this(gateway, AppContext.BaseDirectory, new HttpClientHandler { AllowAutoRedirect = false })
    {
    }

    internal NexusGatewayLogin(Uri gateway, string installDirectory, HttpMessageHandler handler)
    {
        if (!gateway.IsAbsoluteUri || gateway.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(gateway.UserInfo) || !string.IsNullOrEmpty(gateway.Query) ||
            !string.IsNullOrEmpty(gateway.Fragment))
            throw new ArgumentException("Gateway endpoint must be an HTTPS origin.", nameof(gateway));
        this.gateway = gateway;
        this.installDirectory = installDirectory;
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
    }

    public Task<NexusGatewayLoginResult> LoginAsync(
        string email, string password, CancellationToken cancellationToken = default) =>
        LoginWithHelloAsync(LoadInstalledHello(), email, password, cancellationToken);

    private async Task<NexusGatewayLoginResult> LoginWithHelloAsync(
        ClientVersionHello hello, string email, string password, CancellationToken cancellationToken)
    {
        using var versionResponse = await http.PostAsJsonAsync(
            new Uri(gateway, "/api/v1/client/version"), hello, cancellationToken);
        versionResponse.EnsureSuccessStatusCode();
        var decision = await versionResponse.Content.ReadFromJsonAsync<ClientVersionDecision>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway version response is empty.");
        if (!decision.SessionAllowed)
        {
            if (decision.Status is not (ClientVersionStatus.UpdateRequired or ClientVersionStatus.ProtocolUnsupported))
                throw new InvalidDataException("Gateway version response is contradictory.");
            return new NexusGatewayLoginResult(decision, null, null, null);
        }
        if (decision.Status is not (ClientVersionStatus.Supported or ClientVersionStatus.UpdateRecommended) ||
            string.IsNullOrWhiteSpace(decision.HandshakeToken))
            throw new InvalidDataException("Gateway version response has no valid handshake proof.");

        using var loginResponse = await http.PostAsJsonAsync(
            new Uri(gateway, "/api/v1/auth/login"),
            new GatewayCredentials(email, password, decision.HandshakeToken), cancellationToken);
        if (loginResponse.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway credentials were rejected.");
        if (loginResponse.StatusCode == HttpStatusCode.Conflict)
            throw new AccountAlreadyInSessionException();
        if (!loginResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway login failed with HTTP {(int)loginResponse.StatusCode}.");
        var login = await loginResponse.Content.ReadFromJsonAsync<GatewayLoginResponse>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway login response is empty.");
        if (string.IsNullOrWhiteSpace(login.AccessToken) || login.AccountId == Guid.Empty ||
            login.SessionId == Guid.Empty)
            throw new InvalidDataException("Gateway login response is incomplete.");
        var capabilities = await ReadCapabilitiesAsync(cancellationToken);
        return new NexusGatewayLoginResult(decision, login.AccessToken, login.RefreshToken, login.SessionId,
            AccountId: login.AccountId,
            GuildAllianceManagementEnabled: capabilities.Contains("guild_alliance_management_v1", StringComparer.Ordinal),
            MmorpgChatEnabled: capabilities.Contains("mmorpg_chat_v1", StringComparer.Ordinal),
            PartyManagementEnabled: capabilities.Contains("party_management_v1", StringComparer.Ordinal));
    }

    private async Task<string[]> ReadCapabilitiesAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(gateway, "/api/v1/capabilities"), cancellationToken);
            if (!response.IsSuccessStatusCode) return [];
            var capabilities = await response.Content.ReadFromJsonAsync<GatewayCapabilities>(
                cancellationToken: cancellationToken);
            return capabilities?.Capabilities ?? [];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException)
        {
            return [];
        }
    }

    public Task<ChatSendResultV1> SendChatAsync(string accessToken, ChatSendRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostChatAsync<ChatSendRequestV1, ChatSendResultV1>("/api/v1/chat/send", accessToken, request,
            value => value.IsValid(), (result, value) => result.IsValidFor(value), cancellationToken);

    public Task<ChatReadResultV1> ReadChatAsync(string accessToken, ChatReadRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostChatAsync<ChatReadRequestV1, ChatReadResultV1>("/api/v1/chat/read", accessToken, request,
            value => value.IsValid(), (result, value) => result.IsValidFor(value), cancellationToken);

    private async Task<TResponse> PostChatAsync<TRequest, TResponse>(string path, string accessToken,
        TRequest request, Func<TRequest, bool> requestValid, Func<TResponse, TRequest, bool> responseValid,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ArgumentException("Gateway access token is required.", nameof(accessToken));
        if (request is null || !requestValid(request))
            throw new ArgumentException("Gateway chat request is invalid.", nameof(request));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(gateway, path));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway chat request rejected the active session.");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retryAfter = response.Headers.RetryAfter?.Delta;
            if (retryAfter is null && response.Headers.RetryAfter?.Date is { } retryDate)
                retryAfter = retryDate - DateTimeOffset.UtcNow;
            throw new GatewayRateLimitedException(TimeSpan.FromSeconds(
                Math.Clamp(Math.Ceiling(retryAfter?.TotalSeconds ?? 5), 1, 60)));
        }
        var result = await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken);
        if (result is null || !responseValid(result, request))
            throw new InvalidDataException($"Gateway chat response was empty or invalid (HTTP {(int)response.StatusCode}).");
        if (!response.IsSuccessStatusCode && response.StatusCode is not (HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest))
            throw new HttpRequestException($"Gateway chat request failed with HTTP {(int)response.StatusCode}.");
        return result;
    }

    public async Task<NexusGatewayLoginResult> LoginAndPlaceAsync(
        string email, string password, string targetSystem, string region,
        CancellationToken cancellationToken = default, string? selectedCharacterName = null)
    {
        var hello = LoadInstalledHello();
        var login = await LoginWithHelloAsync(hello, email, password, cancellationToken);
        if (!login.LoggedIn)
            return login;
        long? characterId = null;
        string? expectedSystemId = null;
        if (!string.IsNullOrWhiteSpace(selectedCharacterName))
        {
            var roster = await ListCharactersAsync(login.AccessToken!, login.AccountId!.Value,
                login.SessionId!.Value, cancellationToken);
            var matches = roster.Where(character => string.Equals(character.DisplayName,
                selectedCharacterName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException(matches.Length == 0
                    ? "The selected Gateway character does not exist in this account."
                    : "The selected Gateway character name is ambiguous.");
            characterId = matches[0].CharacterId;
            expectedSystemId = matches[0].SystemId;
            if (string.IsNullOrWhiteSpace(expectedSystemId))
            {
                expectedSystemId = await RecoverCharacterSystemMetadataAsync(login.AccessToken!,
                    login.AccountId.Value, login.SessionId!.Value, characterId.Value, cancellationToken);
                roster = await ListCharactersAsync(login.AccessToken!, login.AccountId.Value,
                    login.SessionId.Value, cancellationToken);
                var recovered = roster.SingleOrDefault(character => character.CharacterId == characterId);
                if (recovered is null || string.IsNullOrWhiteSpace(recovered.SystemId) ||
                    !string.Equals(recovered.SystemId, expectedSystemId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Gateway did not persist the recovered character system.");
                expectedSystemId = recovered.SystemId;
            }
        }
        var result = await RequestPlacementAsync(login, targetSystem, region, characterId, cancellationToken);
        if (expectedSystemId is not null &&
            !string.Equals(result.SystemId, expectedSystemId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Gateway placement does not match the selected character's saved system.");
        return result;
    }

    public async Task<NexusGatewayLoginResult> PlaceCharacterAsync(
        NexusGatewayLoginResult login, string region, long characterId,
        CancellationToken cancellationToken = default)
    {
        if (!login.LoggedIn || login.AccountId is not Guid accountId || accountId == Guid.Empty ||
            login.SessionId is not Guid sessionId || sessionId == Guid.Empty || characterId <= 0)
            throw new ArgumentException("A valid Gateway login and character are required.", nameof(login));
        var roster = await ListCharactersAsync(login.AccessToken!, accountId, sessionId, cancellationToken);
        var selected = roster.SingleOrDefault(character => character.CharacterId == characterId);
        if (selected is null)
            throw new InvalidDataException("The selected Gateway character does not exist in this account.");
        if (string.IsNullOrWhiteSpace(selected.SystemId))
        {
            var recoveredSystem = await RecoverCharacterSystemMetadataAsync(login.AccessToken!, accountId,
                sessionId, characterId, cancellationToken);
            roster = await ListCharactersAsync(login.AccessToken!, accountId, sessionId, cancellationToken);
            selected = roster.SingleOrDefault(character => character.CharacterId == characterId);
            if (selected is null || string.IsNullOrWhiteSpace(selected.SystemId) ||
                !string.Equals(selected.SystemId, recoveredSystem, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Gateway did not persist the recovered character system.");
        }
        var result = await RequestPlacementAsync(login, "", region, characterId, cancellationToken);
        if (!string.Equals(result.SystemId, selected.SystemId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Gateway placement does not match the selected character's saved system.");
        return result;
    }

    public Task<NexusGatewayLoginResult> PlaceDefaultCharacterlessAsync(
        NexusGatewayLoginResult login, string targetSystem, string region,
        CancellationToken cancellationToken = default) =>
        RequestPlacementAsync(login, targetSystem, region, null, cancellationToken);

    private async Task<NexusGatewayLoginResult> RequestPlacementAsync(
        NexusGatewayLoginResult login, string targetSystem, string region, long? characterId,
        CancellationToken cancellationToken)
    {
        if (!login.LoggedIn || login.AccessToken is null || login.SessionId is not Guid sessionId ||
            sessionId == Guid.Empty)
            throw new ArgumentException("An active Gateway login is required.", nameof(login));
        if (characterId is null && string.IsNullOrWhiteSpace(targetSystem))
            throw new ArgumentException("Target system is required.", nameof(targetSystem));
        var hello = LoadInstalledHello();
        var requestId = Guid.NewGuid();
        var placement = new PlacementRequest
        {
            RequestId = requestId,
            SessionId = sessionId,
            CharacterId = characterId,
            TargetSystem = characterId is null ? targetSystem : "character-selection",
            ClientBuild = hello.BuildId,
            Region = region,
            IdempotencyKey = requestId.ToString("N")
        };
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "/api/v1/placement/request"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        message.Content = JsonContent.Create(placement);
        using var response = await http.SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway placement failed with HTTP {(int)response.StatusCode}.");
        var envelope = await response.Content.ReadFromJsonAsync<GatewayPlacementEnvelope>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway placement response is empty.");
        var decision = envelope.Decision;
        if (decision is null || decision.RequestId != requestId || !decision.Accepted ||
            string.IsNullOrWhiteSpace(decision.Endpoint) || string.IsNullOrWhiteSpace(decision.JoinTicket) ||
            string.IsNullOrWhiteSpace(decision.InstanceId) || string.IsNullOrWhiteSpace(decision.SystemId) ||
            decision.ExpiresUtc.Kind != DateTimeKind.Utc || decision.ExpiresUtc <= DateTime.UtcNow)
            throw new InvalidDataException("Gateway placement response is invalid.");
        return login with
        {
            GameEndpoint = decision.Endpoint,
            JoinTicket = decision.JoinTicket,
            InstanceId = decision.InstanceId,
            SystemId = decision.SystemId,
            CharacterId = characterId
        };
    }

    public async Task<CharacterRosterEntryV1[]> ListCharactersAsync(string accessToken, Guid accountId,
        Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || accountId == Guid.Empty || sessionId == Guid.Empty)
            throw new ArgumentException("Gateway access token, account and session are required.");
        var request = new CharacterRosterRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(gateway, "/api/v1/characters/list"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway character roster rejected the active session.");
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character roster failed with HTTP {(int)response.StatusCode}.");
        var roster = await response.Content.ReadFromJsonAsync<CharacterRosterResultV1>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway character roster response is empty.");
        if (!roster.IsValid() || roster.CorrelationId != request.CorrelationId || !roster.Accepted)
            throw new InvalidDataException("Gateway character roster response is invalid or rejected.");
        return roster.Characters;
    }

    public async Task<SocialMembershipReadResultV1> ReadSocialMembershipAsync(string accessToken, Guid accountId,
        Guid sessionId, long characterId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || accountId == Guid.Empty || sessionId == Guid.Empty || characterId <= 0)
            throw new ArgumentException("Gateway social membership identity is incomplete.");
        var request = new SocialMembershipReadRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId, CharacterId = characterId
        };
        if (!request.IsValid()) throw new ArgumentException("Gateway social membership request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(gateway, "/api/v1/social/membership"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway social membership rejected the active session.");
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway social membership failed with HTTP {(int)response.StatusCode}.");
        var result = await response.Content.ReadFromJsonAsync<SocialMembershipReadResultV1>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway social membership response is empty.");
        if (!result.IsValidFor(request) || !result.Accepted)
            throw new InvalidDataException("Gateway social membership response is invalid or rejected.");
        return result;
    }

    public Task<GuildCreateResultV1> CreateGuildAsync(string accessToken, GuildCreateRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostSocialAsync<GuildCreateRequestV1, GuildCreateResultV1>("/api/v1/social/guilds/create", accessToken, request,
            static (result, value) => result.IsValidFor(value), cancellationToken);

    public Task<GuildMutationResultV1> MutateGuildAsync(string accessToken, GuildMutationRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostSocialAsync<GuildMutationRequestV1, GuildMutationResultV1>("/api/v1/social/guilds/mutate", accessToken, request,
            static (result, value) => result.IsValidFor(value), cancellationToken);

    public Task<AllianceCreateResultV1> CreateAllianceAsync(string accessToken, AllianceCreateRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostSocialAsync<AllianceCreateRequestV1, AllianceCreateResultV1>("/api/v1/social/alliances/create", accessToken, request,
            static (result, value) => result.IsValidFor(value), cancellationToken);

    public Task<AllianceMutationResultV1> MutateAllianceAsync(string accessToken, AllianceMutationRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostSocialAsync<AllianceMutationRequestV1, AllianceMutationResultV1>("/api/v1/social/alliances/mutate", accessToken, request,
            static (result, value) => result.IsValidFor(value), cancellationToken);

    public Task<PartyMutationResultV1> MutatePartyAsync(string accessToken, PartyMutationRequestV1 request,
        CancellationToken cancellationToken = default) =>
        PostSocialAsync<PartyMutationRequestV1, PartyMutationResultV1>("/api/v1/social/parties/mutate", accessToken, request,
            static (result, value) => result.IsValidFor(value), cancellationToken);

    private async Task<TResponse> PostSocialAsync<TRequest, TResponse>(string path, string accessToken,
        TRequest request, Func<TResponse, TRequest, bool> validate, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken)) throw new ArgumentException("Gateway access token is required.", nameof(accessToken));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(gateway, path));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway social mutation rejected the active session.");
        var result = await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken);
        if (result is null || !validate(result, request))
            throw new InvalidDataException($"Gateway social response was empty or invalid (HTTP {(int)response.StatusCode}).");
        if (!response.IsSuccessStatusCode && response.StatusCode is not (HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest))
            throw new HttpRequestException($"Gateway social mutation failed with HTTP {(int)response.StatusCode}.");
        return result;
    }

    private async Task<string> RecoverCharacterSystemMetadataAsync(string accessToken, Guid accountId,
        Guid sessionId, long characterId, CancellationToken cancellationToken)
    {
        var request = new CharacterSystemMetadataRecoveryRequestV1
        {
            CorrelationId = Guid.NewGuid(),
            AccountId = accountId,
            SessionId = sessionId,
            CharacterId = characterId
        };
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "/api/v1/characters/system/recover"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway character system recovery rejected the active session.");
        var recovery = await response.Content.ReadFromJsonAsync<CharacterSystemMetadataRecoveryResultV1>(
            cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode || recovery is null || !recovery.IsValid() ||
            recovery.CorrelationId != request.CorrelationId ||
            recovery.CharacterId != characterId || !recovery.Accepted || string.IsNullOrWhiteSpace(recovery.SystemId))
            throw new InvalidDataException($"Gateway character system recovery failed: {recovery?.ReasonCode ?? "empty response"}.");
        return recovery.SystemId;
    }

    /// <summary>Requests a target reservation for a transfer that the source server has approved for preparation.</summary>
    public async Task<TransferStartResult> StartTransferAsync(
        string accessToken, TransferStartRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ArgumentException("Gateway access token is required.", nameof(accessToken));
        if (request.TransferId == Guid.Empty || request.SessionId == Guid.Empty || request.CharacterId <= 0 ||
            request.TargetInstanceId is { Length: > 96 } || string.IsNullOrWhiteSpace(request.TargetSystemId) ||
            request.ExpiresUtc.Kind != DateTimeKind.Utc || request.ExpiresUtc <= DateTime.UtcNow ||
            string.IsNullOrWhiteSpace(request.IdempotencyKey))
            throw new ArgumentException("Transfer request is incomplete or expired.", nameof(request));

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(gateway, "/api/v1/transfers/start"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string? reasonCode = null;
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            try
            {
                using var document = JsonDocument.Parse(errorBody);
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("error", out var error) &&
                    error.ValueKind == JsonValueKind.String)
                    reasonCode = error.GetString();
            }
            catch (JsonException) { }
            var reason = string.IsNullOrWhiteSpace(reasonCode) ? "" : $" ({reasonCode})";
            throw new HttpRequestException(
                $"Gateway transfer preparation failed with HTTP {(int)response.StatusCode}{reason}.");
        }
        var result = await response.Content.ReadFromJsonAsync<TransferStartResult>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway transfer response is empty.");
        var prepared = result.Prepared;
        if (prepared is null || prepared.TransferId != request.TransferId || !prepared.Accepted ||
            string.IsNullOrWhiteSpace(prepared.TransferTicket) || prepared.ExpiresUtc.Kind != DateTimeKind.Utc ||
            prepared.ExpiresUtc <= DateTime.UtcNow || prepared.ExpiresUtc > request.ExpiresUtc ||
            string.IsNullOrWhiteSpace(result.SourceInstanceId) || string.IsNullOrWhiteSpace(result.TargetEndpoint) ||
            string.IsNullOrWhiteSpace(result.TargetInstanceId) ||
            !string.Equals(result.TargetSystemId, request.TargetSystemId, StringComparison.Ordinal) || result.LeaseVersion < 0)
            throw new InvalidDataException("Gateway transfer response is invalid.");
        return result;
    }

    public async Task<NexusGatewayRefreshResult> RefreshAsync(
        Guid sessionId, string refreshToken, CancellationToken cancellationToken = default)
    {
        if (sessionId == Guid.Empty || string.IsNullOrWhiteSpace(refreshToken))
            throw new ArgumentException("Gateway refresh session and token are required.");
        using var response = await http.PostAsJsonAsync(
            new Uri(gateway, "/api/v1/auth/refresh"),
            new GatewayRefreshRequest(sessionId, refreshToken), cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Gateway session expired or refresh token was rejected.");
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway token refresh failed with HTTP {(int)response.StatusCode}.");
        var login = await response.Content.ReadFromJsonAsync<GatewayLoginResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Gateway refresh response is empty.");
        if (string.IsNullOrWhiteSpace(login.AccessToken) || string.IsNullOrWhiteSpace(login.RefreshToken) ||
            login.SessionId != sessionId || login.ExpiresAtUtc.Kind != DateTimeKind.Utc ||
            login.ExpiresAtUtc <= DateTime.UtcNow)
            throw new InvalidDataException("Gateway refresh response is invalid.");
        return new NexusGatewayRefreshResult(login.AccessToken, login.RefreshToken, sessionId, login.ExpiresAtUtc);
    }

    internal ClientVersionHello LoadInstalledHello()
    {
        try
        {
            var path = Path.Combine(installDirectory, "client-version.json");
            using var stream = SDLIOStream.OpenRead(path);
            if (stream.Length is 0 or > 16_384)
                throw new InvalidDataException("Installed client version metadata has an invalid size.");
            var hello = JsonSerializer.Deserialize<ClientVersionHello>(stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidDataException("Installed client version metadata is empty.");
            if (string.IsNullOrWhiteSpace(hello.ClientVersion) || string.IsNullOrWhiteSpace(hello.BuildId) ||
                hello.ProtocolVersion < 1 || string.IsNullOrWhiteSpace(hello.DataManifestId) ||
                string.IsNullOrWhiteSpace(hello.Platform) || string.IsNullOrWhiteSpace(hello.Channel) ||
                hello.Capabilities is null)
                throw new InvalidDataException("Installed client version metadata is incomplete.");
            return hello;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new ClientVersionMetadataException("Installed client version metadata requires repair.", error);
        }
    }

    public void Dispose() => http.Dispose();

    private sealed record GatewayCredentials(string Email, string Password, string HandshakeToken);
    private sealed record GatewayCapabilities(string[] Capabilities);
    private sealed record GatewayRefreshRequest(Guid SessionId, string RefreshToken);
    private sealed record GatewayLoginResponse(
        string AccessToken, string RefreshToken, Guid AccountId, Guid SessionId, DateTime ExpiresAtUtc);
    private sealed record GatewayPlacementEnvelope(PlacementDecision Decision, bool Duplicate);
}
