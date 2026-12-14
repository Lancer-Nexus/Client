using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;

namespace LibreLancer.Server;

public sealed record GatewayCharacterLease(long CharacterId, string LeaseToken, long LeaseVersion,
    DateTimeOffset ValidUntilUtc);

public sealed class GatewayCharacterLeaseClient
{
    private readonly Uri gateway;
    private readonly string instanceKey;
    private readonly HttpClient http;

    public GatewayCharacterLeaseClient(Uri gateway, string instanceKey, HttpClient http)
    {
        if (!gateway.IsAbsoluteUri || gateway.Scheme != Uri.UriSchemeHttps ||
            gateway.AbsolutePath != "/" || !string.IsNullOrEmpty(gateway.UserInfo) || !string.IsNullOrEmpty(gateway.Query) ||
            !string.IsNullOrEmpty(gateway.Fragment))
            throw new ArgumentException("Gateway URL must be an HTTPS origin.", nameof(gateway));
        if (string.IsNullOrWhiteSpace(instanceKey) || instanceKey.Length < 32)
            throw new ArgumentException("Gateway instance key is invalid.", nameof(instanceKey));
        this.gateway = new Uri(gateway.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        this.instanceKey = instanceKey;
        this.http = http ?? throw new ArgumentNullException(nameof(http));
    }

    public async Task<GatewayCharacterLease> ResolveAndAcquireAsync(Guid accountId, Guid sessionId,
        string displayName, CancellationToken cancellationToken = default)
    {
        var identity = await ResolveIdentityAsync(accountId, sessionId, displayName, cancellationToken)
            .ConfigureAwait(false);

        var leaseTokenPayload = Encoding.UTF8.GetBytes(
            $"character-lease-v1:{accountId:D}:{sessionId:D}:{identity.CharacterId!.Value}");
        var instanceKeyBytes = Encoding.UTF8.GetBytes(instanceKey);
        var leaseTokenBytes = HMACSHA256.HashData(instanceKeyBytes, leaseTokenPayload);
        var leaseToken = Convert.ToBase64String(leaseTokenBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        CryptographicOperations.ZeroMemory(leaseTokenBytes);
        CryptographicOperations.ZeroMemory(leaseTokenPayload);
        CryptographicOperations.ZeroMemory(instanceKeyBytes);
        var acquireRequest = new CharacterLeaseAcquireRequestV1
        {
            CorrelationId = Guid.NewGuid(), JoinTicket = identity.LeaseTicket,
            LeaseToken = leaseToken, CharacterId = identity.CharacterId.Value
        };
        if (!acquireRequest.IsValid())
            throw new InvalidDataException("Gateway issued an invalid character lease request.");

        using var acquireMessage = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/acquire-character-lease"));
        acquireMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        acquireMessage.Content = JsonContent.Create(acquireRequest);
        using var acquireResponse = await http.SendAsync(acquireMessage, cancellationToken).ConfigureAwait(false);
        if (!acquireResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character lease acquisition failed with HTTP {(int)acquireResponse.StatusCode}.");
        var acquired = await acquireResponse.Content.ReadFromJsonAsync<CharacterLeaseAcquireResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (acquired is null || !acquired.IsValid() || acquired.CorrelationId != acquireRequest.CorrelationId)
            throw new InvalidDataException("Gateway character lease response is invalid.");
        if (!acquired.Accepted)
            throw new InvalidOperationException($"Gateway character lease rejected: {acquired.ReasonCode}.");
        return new GatewayCharacterLease(identity.CharacterId.Value, leaseToken, acquired.LeaseVersion!.Value,
            acquired.ValidUntilUtc!.Value);
    }

    public async Task<long> ResolveCharacterIdentityAsync(Guid accountId, Guid sessionId, string displayName,
        CancellationToken cancellationToken = default)
    {
        var identity = await ResolveIdentityAsync(accountId, sessionId, displayName, cancellationToken)
            .ConfigureAwait(false);
        return identity.CharacterId!.Value;
    }

    public async Task<long> RegisterNewCharacterAsync(Guid accountId, Guid sessionId, string displayName,
        byte[] initialSaveGame, string? systemId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initialSaveGame);
        var characterId = await ResolveCharacterIdentityAsync(accountId, sessionId, displayName, cancellationToken)
            .ConfigureAwait(false);
        var requestBody = new CharacterBootstrapRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId,
            CharacterId = characterId, Payload = initialSaveGame,
            SystemId = NormalizeSystemId(systemId)
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character bootstrap request is invalid.", nameof(initialSaveGame));
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/bootstrap"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var result = await response.Content.ReadFromJsonAsync<CharacterBootstrapResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result is null || !result.IsValid() || result.CorrelationId != requestBody.CorrelationId)
            throw new InvalidDataException("Gateway character bootstrap response is invalid.");
        if (!response.IsSuccessStatusCode || !result.Accepted)
            throw new InvalidOperationException($"Gateway character bootstrap rejected: {result.ReasonCode}.");
        return characterId;
    }

    public async Task<CharacterRosterEntryV1[]> ListCharactersAsync(Guid accountId, Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterRosterRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character roster request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/list"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character roster request failed with HTTP {(int)response.StatusCode}.");
        var roster = await response.Content.ReadFromJsonAsync<CharacterRosterResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (roster is null || !roster.IsValid() || roster.CorrelationId != requestBody.CorrelationId || !roster.Accepted)
            throw new InvalidDataException("Gateway character roster response is invalid or rejected.");
        return roster.Characters;
    }

    public async Task<CharacterSaveSnapshotV1?> ReadCharacterPreviewAsync(Guid accountId, Guid sessionId,
        long characterId, CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterSnapshotPreviewRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId, CharacterId = characterId
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character snapshot preview request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/snapshot/preview"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character preview request failed with HTTP {(int)response.StatusCode}.");
        var snapshot = await response.Content.ReadFromJsonAsync<CharacterSaveSnapshotV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (snapshot is null || !snapshot.IsValid() || snapshot.CorrelationId != requestBody.CorrelationId ||
            snapshot.CharacterId != characterId)
            throw new InvalidDataException("Gateway character preview response is invalid.");
        return snapshot;
    }

    public async Task DeleteCharacterAsync(Guid accountId, Guid sessionId, long characterId,
        CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterDeletionRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId, CharacterId = characterId
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character deletion request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/delete"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var result = await response.Content.ReadFromJsonAsync<CharacterDeletionResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result is null || !result.IsValid() || result.CorrelationId != requestBody.CorrelationId)
            throw new InvalidDataException("Gateway character deletion response is invalid.");
        if (!response.IsSuccessStatusCode || !result.Accepted)
            throw new InvalidOperationException($"Gateway character deletion rejected: {result.ReasonCode}.");
    }

    private async Task<CharacterIdentityResolveResultV1> ResolveIdentityAsync(Guid accountId, Guid sessionId,
        string displayName, CancellationToken cancellationToken)
    {
        var resolveRequest = new CharacterIdentityResolveRequestV1
        {
            CorrelationId = Guid.NewGuid(), AccountId = accountId, SessionId = sessionId,
            DisplayName = displayName
        };
        if (!resolveRequest.IsValid())
            throw new ArgumentException("Character identity request is invalid.", nameof(displayName));

        using var resolveMessage = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/resolve-identity"));
        resolveMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        resolveMessage.Content = JsonContent.Create(resolveRequest);
        using var resolveResponse = await http.SendAsync(resolveMessage, cancellationToken).ConfigureAwait(false);
        if (!resolveResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character identity resolution failed with HTTP {(int)resolveResponse.StatusCode}.");
        var identity = await resolveResponse.Content.ReadFromJsonAsync<CharacterIdentityResolveResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (identity is null || !identity.IsValid() || identity.CorrelationId != resolveRequest.CorrelationId)
            throw new InvalidDataException("Gateway character identity response is invalid.");
        if (!identity.Accepted)
            throw new InvalidOperationException($"Gateway character identity rejected: {identity.ReasonCode}.");
        if (identity.CharacterId is not > 0 || string.IsNullOrWhiteSpace(identity.LeaseTicket))
            throw new InvalidDataException("Gateway returned an incomplete character identity.");
        return identity;
    }

    public async Task<GatewayCharacterLease> RenewAsync(long characterId, string leaseToken, long leaseVersion,
        CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterLeaseRenewRequestV1
        {
            CorrelationId = Guid.NewGuid(), CharacterId = characterId,
            LeaseToken = leaseToken, LeaseVersion = leaseVersion
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character lease renewal request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/renew-character-lease"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character lease renewal failed with HTTP {(int)response.StatusCode}.");
        var renewed = await response.Content.ReadFromJsonAsync<CharacterLeaseRenewResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (renewed is null || !renewed.IsValid() || renewed.CorrelationId != requestBody.CorrelationId ||
            !renewed.Accepted || renewed.LeaseVersion != leaseVersion)
            throw new InvalidDataException("Gateway character lease renewal response is invalid or rejected.");
        return new GatewayCharacterLease(characterId, leaseToken, leaseVersion, renewed.ValidUntilUtc!.Value);
    }

    public async Task ReleaseAsync(long characterId, Guid sessionId, string leaseToken, long leaseVersion,
        CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterLeaseReleaseRequestV1
        {
            CorrelationId = Guid.NewGuid(), CharacterId = characterId, SessionId = sessionId,
            LeaseToken = leaseToken, LeaseVersion = leaseVersion
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character lease release request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/release-character-lease"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var released = await response.Content.ReadFromJsonAsync<CharacterLeaseReleaseResultV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (released is null || !released.IsValid() || released.CorrelationId != requestBody.CorrelationId ||
            released.LeaseVersion != leaseVersion)
            throw new InvalidDataException("Gateway character lease release response is invalid.");
        if (!response.IsSuccessStatusCode || !released.Released)
            throw new InvalidOperationException($"Gateway character lease release rejected: {released.ReasonCode}.");
    }

    public async Task<CharacterSaveSnapshotV1?> ReadSnapshotAsync(long characterId, string leaseToken,
        long leaseVersion, CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterSaveSnapshotReadRequestV1
        {
            CorrelationId = Guid.NewGuid(), CharacterId = characterId,
            LeaseToken = leaseToken, LeaseVersion = leaseVersion
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character snapshot read request is invalid.");
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/snapshot/read"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Content = JsonContent.Create(requestBody);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.ServiceUnavailable) return null;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Gateway character snapshot read failed with HTTP {(int)response.StatusCode}.");
        var snapshot = await response.Content.ReadFromJsonAsync<CharacterSaveSnapshotV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (snapshot is null || !snapshot.IsValid() || snapshot.CorrelationId != requestBody.CorrelationId ||
            snapshot.CharacterId != characterId || snapshot.LeaseVersion != leaseVersion)
            throw new InvalidDataException("Gateway character snapshot response is invalid.");
        return snapshot;
    }

    public async Task<long> WriteSnapshotAsync(long characterId, string leaseToken, long leaseVersion,
        long revision, byte[] payload, string? systemId, CancellationToken cancellationToken = default)
    {
        var requestBody = new CharacterSaveSnapshotWriteRequestV1
        {
            CorrelationId = Guid.NewGuid(), CharacterId = characterId, LeaseToken = leaseToken,
            LeaseVersion = leaseVersion, Revision = revision, Payload = payload,
            SystemId = NormalizeSystemId(systemId)
        };
        if (!requestBody.IsValid())
            throw new ArgumentException("Character snapshot write request is invalid.");
        const int maxAttempts = 3;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                using var message = new HttpRequestMessage(HttpMethod.Post,
                    new Uri(gateway, "api/v1/game/characters/snapshot/write"));
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
                message.Content = JsonContent.Create(requestBody);
                using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
                if (IsTransientSnapshotStatus(response.StatusCode) && attempt < maxAttempts - 1)
                {
                    response.Dispose();
                    await Task.Delay(TimeSpan.FromMilliseconds(250 * (1 << attempt)), cancellationToken)
                        .ConfigureAwait(false);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException(
                        $"Gateway character snapshot write failed with HTTP {(int)response.StatusCode}.",
                        null, response.StatusCode);
                var result = await response.Content.ReadFromJsonAsync<CharacterSaveSnapshotWriteResultV1>(
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                if (result is null || !result.IsValid() || result.CorrelationId != requestBody.CorrelationId ||
                    !result.Accepted || result.Revision != revision)
                    throw new InvalidDataException("Gateway character snapshot write was rejected or invalid.");
                return result.Revision!.Value;
            }
            catch (HttpRequestException error) when (error.StatusCode is null && attempt < maxAttempts - 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * (1 << attempt)), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        throw new HttpRequestException("Gateway character snapshot write failed after transient retries.");
    }

    private static bool IsTransientSnapshotStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private static string? NormalizeSystemId(string? systemId) =>
        string.IsNullOrWhiteSpace(systemId) ? null : systemId.Trim().ToLowerInvariant();

    public async Task<MarketTradeQuoteReadResponseV1> ReadMarketTradeQuoteAsync(
        MarketTradeQuoteReadRequestV1 request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid())
            throw new ArgumentException("Market trade quote request is invalid.", nameof(request));
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/market-trades/quote"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is not (System.Net.HttpStatusCode.OK or System.Net.HttpStatusCode.Conflict or
            System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest))
            throw new HttpRequestException($"Gateway market quote failed with HTTP {(int)response.StatusCode}.");
        var result = await response.Content.ReadFromJsonAsync<MarketTradeQuoteReadResponseV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result is null || !result.IsValidFor(request))
            throw new InvalidDataException("Gateway market quote response is invalid.");
        return result;
    }

    public async Task<MarketTradeCommitResponseV1> CommitMarketTradeAsync(
        MarketTradeCommitRequestV1 request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid())
            throw new ArgumentException("Market trade commit request is invalid.", nameof(request));
        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(gateway, "api/v1/game/characters/market-trades/commit"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", instanceKey);
        message.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        message.Content = JsonContent.Create(request);
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is not (System.Net.HttpStatusCode.OK or System.Net.HttpStatusCode.Accepted or
            System.Net.HttpStatusCode.Conflict or System.Net.HttpStatusCode.NotFound))
            throw new HttpRequestException($"Gateway market trade commit failed with HTTP {(int)response.StatusCode}.");
        var result = await response.Content.ReadFromJsonAsync<MarketTradeCommitResponseV1>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result is null || !result.IsValidFor(request))
            throw new InvalidDataException("Gateway market trade commit response is invalid.");
        return result;
    }
}
