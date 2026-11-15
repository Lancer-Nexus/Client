using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;
using LibreLancer.Server;
using Xunit;

namespace LibreLancer.Tests;

public sealed class GatewayCharacterLeaseClientTests
{
    [Fact]
    public async Task ResolvesStableIdThenAcquiresItsSignedLease()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var account = Guid.NewGuid();
        var session = Guid.NewGuid();
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var lease = await client.ResolveAndAcquireAsync(account, session, "Pilot One");

        Assert.Equal(918, lease.CharacterId);
        Assert.Equal(1, lease.LeaseVersion);
        Assert.Equal("lj1.signed", handler.AcquireRequest!.JoinTicket);
        Assert.Equal(918, handler.AcquireRequest.CharacterId);
        Assert.Equal(43, handler.AcquireRequest.LeaseToken.Length);
        Assert.Equal(new[]
        {
            "/api/v1/game/characters/resolve-identity",
            "/api/v1/game/acquire-character-lease"
        }, handler.Paths);
        Assert.All(handler.Authorizations, value => Assert.Equal("Bearer " + new string('k', 32), value));
    }

    [Fact]
    public async Task RenewsTheSameLeaseFenceAndToken()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);
        var acquired = await client.ResolveAndAcquireAsync(Guid.NewGuid(), Guid.NewGuid(), "Pilot One");

        var renewed = await client.RenewAsync(acquired.CharacterId, acquired.LeaseToken, acquired.LeaseVersion);

        Assert.Equal(acquired.CharacterId, renewed.CharacterId);
        Assert.Equal(acquired.LeaseToken, renewed.LeaseToken);
        Assert.Equal(acquired.LeaseVersion, renewed.LeaseVersion);
        Assert.Equal("/api/v1/game/renew-character-lease", handler.Paths[^1]);
        Assert.Equal(acquired.LeaseToken, handler.RenewRequest!.LeaseToken);
        Assert.Equal(acquired.LeaseVersion, handler.RenewRequest.LeaseVersion);
    }

    [Fact]
    public async Task ReleasesTheExactSessionTokenAndLeaseFence()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var session = Guid.NewGuid();
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        await client.ReleaseAsync(918, session, new string('t', 43), 6);

        Assert.Equal("/api/v1/game/release-character-lease", handler.Paths[^1]);
        Assert.Equal(918, handler.ReleaseRequest!.CharacterId);
        Assert.Equal(session, handler.ReleaseRequest.SessionId);
        Assert.Equal(new string('t', 43), handler.ReleaseRequest.LeaseToken);
        Assert.Equal(6, handler.ReleaseRequest.LeaseVersion);
        Assert.All(handler.Authorizations, value => Assert.Equal("Bearer " + new string('k', 32), value));
    }

    [Fact]
    public async Task RejectsMismatchedIdentityCorrelationBeforeAcquiringLease()
    {
        var handler = new Handler(mismatchCorrelation: true);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), "instance-key-value-0123456789abcdef", http);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.ResolveAndAcquireAsync(Guid.NewGuid(), Guid.NewGuid(), "Pilot One"));
        Assert.Single(handler.Paths);
    }

    [Fact]
    public async Task ResolvesCharacterIdentityWithoutAcquiringASelectionLease()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var characterId = await client.ResolveCharacterIdentityAsync(Guid.NewGuid(), Guid.NewGuid(), "Pilot One");

        Assert.Equal(918, characterId);
        Assert.Equal(new[] { "/api/v1/game/characters/resolve-identity" }, handler.Paths);
        Assert.Null(handler.AcquireRequest);
    }

    [Fact]
    public async Task PropagatesGatewayNameConflictWithoutAttemptingLeaseAcquisition()
    {
        var handler = new Handler(rejectIdentity: true);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ResolveCharacterIdentityAsync(Guid.NewGuid(), Guid.NewGuid(), "Pilot One"));

        Assert.Contains("character_name_conflict", error.Message);
        Assert.Single(handler.Paths);
        Assert.Null(handler.AcquireRequest);
    }

    [Fact]
    public async Task ReadsAndWritesTheFencedSaveSnapshot()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);
        var lease = await client.ResolveAndAcquireAsync(Guid.NewGuid(), Guid.NewGuid(), "Pilot One");

        var loaded = await client.ReadSnapshotAsync(lease.CharacterId, lease.LeaseToken, lease.LeaseVersion);
        var revision = await client.WriteSnapshotAsync(lease.CharacterId, lease.LeaseToken, lease.LeaseVersion,
            8, [1, 2, 3], "LI03");

        Assert.Equal(7, loaded!.Revision);
        Assert.Equal(new byte[] { 9, 8, 7 }, loaded.Payload);
        Assert.Equal(8, revision);
        Assert.Equal(lease.CharacterId, handler.SnapshotReadRequest!.CharacterId);
        Assert.Equal(lease.LeaseVersion, handler.SnapshotReadRequest.LeaseVersion);
        Assert.Equal(lease.LeaseToken, handler.SnapshotWriteRequest!.LeaseToken);
        Assert.Equal(8, handler.SnapshotWriteRequest.Revision);
        Assert.Equal(new byte[] { 1, 2, 3 }, handler.SnapshotWriteRequest.Payload);
        Assert.Equal("li03", handler.SnapshotWriteRequest.SystemId);
        Assert.Equal("/api/v1/game/characters/snapshot/read", handler.Paths[^2]);
        Assert.Equal("/api/v1/game/characters/snapshot/write", handler.Paths[^1]);
    }

    [Fact]
    public async Task RetriesTemporarySnapshotUnavailableWithSameRevisionAndPayload()
    {
        var handler = new Handler(transientSnapshotWriteFailures: 1);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var revision = await client.WriteSnapshotAsync(918, new string('t', 43), 6, 8, [1, 2, 3], "LI03");

        Assert.Equal(8, revision);
        Assert.Equal(2, handler.SnapshotWriteRequests.Count);
        Assert.Equal(handler.SnapshotWriteRequests[0].CorrelationId, handler.SnapshotWriteRequests[1].CorrelationId);
        Assert.Equal(handler.SnapshotWriteRequests[0].Revision, handler.SnapshotWriteRequests[1].Revision);
        Assert.Equal(handler.SnapshotWriteRequests[0].Payload, handler.SnapshotWriteRequests[1].Payload);
        Assert.Equal("li03", handler.SnapshotWriteRequests[1].SystemId);
    }

    [Fact]
    public async Task ReadsLeaseBoundMarketQuoteAndRetriesPendingCommitWithStableTradeId()
    {
        var handler = new Handler(marketCommitStatus: MarketTradeCommitStatusV1.Pending);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);
        var lease = new GatewayCharacterLease(918, new string('t', 43), 6, DateTimeOffset.UtcNow.AddMinutes(10));
        var quoteRequest = new MarketTradeQuoteReadRequestV1
        {
            CorrelationId = Guid.NewGuid(), CharacterId = lease.CharacterId, LeaseToken = lease.LeaseToken,
            LeaseVersion = lease.LeaseVersion, SystemId = "li01", MarketId = "li01_01_base", GoodId = "commodity_food",
            Side = MarketTradeSideV1.Buy, Quantity = 2
        };

        var quote = await client.ReadMarketTradeQuoteAsync(quoteRequest);
        var tradeId = Guid.NewGuid();
        var reservation = new MarketTradeQuoteReservationRequestV1
        {
            CorrelationId = Guid.NewGuid(), TradeId = tradeId, MarketId = "li01_01_base", SystemId = "li01",
            GoodId = "commodity_food", Side = MarketTradeSideV1.Buy, Quantity = 2, ExpectedMarketRevision = 4,
            ExpectedReputationRevision = quote.ExpectedReputationRevision, ReputationPriceFactorPartsPerMillion = 1_000_000,
            ExpectedQuoteUnitPrice = 10, ExpectedTotalPrice = 20, CharacterId = lease.CharacterId,
            MarketFactionId = "li_n_grp"
        };
        var commit = new MarketTradeCommitRequestV1
        {
            CorrelationId = Guid.NewGuid(), TradeId = tradeId, Reservation = reservation,
            Snapshot = new CharacterSaveSnapshotWriteRequestV1
            {
                CorrelationId = Guid.NewGuid(), CharacterId = lease.CharacterId, LeaseToken = lease.LeaseToken,
                LeaseVersion = lease.LeaseVersion, Revision = 8, Payload = [1, 2, 3]
            }
        };

        var pending = await client.CommitMarketTradeAsync(commit);

        Assert.Equal(MarketQuoteStatusV1.Quoted, quote.Quote!.Status);
        Assert.Equal(quoteRequest.CorrelationId, handler.QuoteRequest!.CorrelationId);
        Assert.Equal(lease.LeaseToken, handler.QuoteRequest.LeaseToken);
        Assert.Equal("/api/v1/game/characters/market-trades/quote", handler.Paths[^2]);
        Assert.Equal(MarketTradeCommitStatusV1.Pending, pending.Status);
        Assert.Equal(tradeId, handler.CommitRequest!.TradeId);
        Assert.Equal(8, handler.CommitRequest.Snapshot.Revision);
        Assert.Equal("/api/v1/game/characters/market-trades/commit", handler.Paths[^1]);
        Assert.All(handler.Authorizations, value => Assert.Equal("Bearer " + new string('k', 32), value));
    }

    [Fact]
    public async Task LoadsAuthoritativeRosterBootstrapsNewCharacterAndDeletesByGatewayId()
    {
        var handler = new Handler();
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);
        var account = Guid.NewGuid();
        var session = Guid.NewGuid();

        var roster = await client.ListCharactersAsync(account, session);
        var characterId = await client.RegisterNewCharacterAsync(account, session, "Pilot One", [1, 2, 3], "LI01");
        var preview = await client.ReadCharacterPreviewAsync(account, session, characterId);
        await client.DeleteCharacterAsync(account, session, characterId);

        Assert.Equal(918, roster[0].CharacterId);
        Assert.Equal("Pilot One", roster[0].DisplayName);
        Assert.Equal(918, characterId);
        Assert.Equal(new byte[] { 5, 6, 7 }, preview!.Payload);
        Assert.Equal(918, handler.BootstrapRequest!.CharacterId);
        Assert.Equal(new byte[] { 1, 2, 3 }, handler.BootstrapRequest.Payload);
        Assert.Equal("li01", handler.BootstrapRequest.SystemId);
        Assert.Equal(918, handler.PreviewRequest!.CharacterId);
        Assert.Equal(918, handler.DeleteRequest!.CharacterId);
        Assert.Equal(new[]
        {
            "/api/v1/game/characters/list",
            "/api/v1/game/characters/resolve-identity",
            "/api/v1/game/characters/bootstrap",
            "/api/v1/game/characters/snapshot/preview",
            "/api/v1/game/characters/delete"
        }, handler.Paths);
        Assert.All(handler.Authorizations, value => Assert.Equal("Bearer " + new string('k', 32), value));
    }

    [Fact]
    public async Task RejectsDeletionWhenGatewayReportsActiveOwnership()
    {
        var handler = new Handler(rejectDeletion: true);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.DeleteCharacterAsync(Guid.NewGuid(), Guid.NewGuid(), 918));

        Assert.Contains("character_in_use", error.Message);
        Assert.Single(handler.Paths);
        Assert.Equal(918, handler.DeleteRequest!.CharacterId);
    }

    [Fact]
    public async Task AllowsNoSnapshotPreviewOnlyForACharacterWithoutLegacySnapshot()
    {
        var handler = new Handler(noPreview: true);
        using var http = new HttpClient(handler);
        var client = new GatewayCharacterLeaseClient(new Uri("https://gateway.test"), new string('k', 32), http);

        var preview = await client.ReadCharacterPreviewAsync(Guid.NewGuid(), Guid.NewGuid(), 918);

        Assert.Null(preview);
        Assert.Single(handler.Paths);
    }

    private sealed class Handler(bool mismatchCorrelation = false, bool rejectIdentity = false,
        bool rejectDeletion = false, bool noPreview = false,
        MarketTradeCommitStatusV1 marketCommitStatus = MarketTradeCommitStatusV1.Committed,
        int transientSnapshotWriteFailures = 0) : HttpMessageHandler
    {
        private int remainingSnapshotWriteFailures = transientSnapshotWriteFailures;
        public List<string> Paths { get; } = [];
        public List<string?> Authorizations { get; } = [];
        public CharacterLeaseAcquireRequestV1? AcquireRequest { get; private set; }
        public CharacterLeaseRenewRequestV1? RenewRequest { get; private set; }
        public CharacterLeaseReleaseRequestV1? ReleaseRequest { get; private set; }
        public CharacterSaveSnapshotReadRequestV1? SnapshotReadRequest { get; private set; }
        public CharacterSaveSnapshotWriteRequestV1? SnapshotWriteRequest { get; private set; }
        public List<CharacterSaveSnapshotWriteRequestV1> SnapshotWriteRequests { get; } = [];
        public CharacterRosterRequestV1? RosterRequest { get; private set; }
        public CharacterBootstrapRequestV1? BootstrapRequest { get; private set; }
        public CharacterSnapshotPreviewRequestV1? PreviewRequest { get; private set; }
        public CharacterDeletionRequestV1? DeleteRequest { get; private set; }
        public MarketTradeQuoteReadRequestV1? QuoteRequest { get; private set; }
        public MarketTradeCommitRequestV1? CommitRequest { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            Authorizations.Add(request.Headers.Authorization?.ToString());
            if (request.RequestUri.AbsolutePath.EndsWith("market-trades/quote", StringComparison.Ordinal))
            {
                QuoteRequest = await request.Content!.ReadFromJsonAsync<MarketTradeQuoteReadRequestV1>(
                    cancellationToken: cancellationToken);
                var quoteRequest = QuoteRequest!.ToMarketQuoteRequest(7);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new MarketTradeQuoteReadResponseV1
                    {
                        CorrelationId = QuoteRequest.CorrelationId, CharacterId = QuoteRequest.CharacterId,
                        LeaseVersion = QuoteRequest.LeaseVersion, ExpectedReputationRevision = 7,
                        Quote = new MarketQuoteResponseV1
                        {
                            CorrelationId = quoteRequest.CorrelationId, CharacterId = quoteRequest.CharacterId,
                            SystemId = quoteRequest.SystemId, MarketId = quoteRequest.MarketId, GoodId = quoteRequest.GoodId,
                            Side = quoteRequest.Side, Quantity = quoteRequest.Quantity, Status = MarketQuoteStatusV1.Quoted,
                            MarketRevision = 4, ReputationRevision = 7, MarketFactionId = "li_n_grp",
                            AppliedReputation = 0, ReputationFactorPartsPerMillion = 1_000_000,
                            QuoteUnitPrice = 10, TotalPrice = 20, ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(10),
                            PricingPolicyVersion = 1
                        }
                    })
                };
            }
            if (request.RequestUri.AbsolutePath.EndsWith("market-trades/commit", StringComparison.Ordinal))
            {
                CommitRequest = await request.Content!.ReadFromJsonAsync<MarketTradeCommitRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(marketCommitStatus == MarketTradeCommitStatusV1.Pending
                    ? HttpStatusCode.Accepted : HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new MarketTradeCommitResponseV1
                    {
                        CorrelationId = CommitRequest!.CorrelationId, TradeId = CommitRequest.TradeId,
                        Status = marketCommitStatus,
                        SnapshotRevision = marketCommitStatus is MarketTradeCommitStatusV1.Committed or MarketTradeCommitStatusV1.Duplicate
                            ? CommitRequest.Snapshot.Revision : null
                    })
                };
            }
            if (request.RequestUri.AbsolutePath.EndsWith("characters/list", StringComparison.Ordinal))
            {
                RosterRequest = await request.Content!.ReadFromJsonAsync<CharacterRosterRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterRosterResultV1
                    {
                        CorrelationId = RosterRequest!.CorrelationId, Accepted = true, ReasonCode = "listed",
                        Characters = [new CharacterRosterEntryV1 { CharacterId = 918, DisplayName = "Pilot One" }]
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("characters/bootstrap", StringComparison.Ordinal))
            {
                BootstrapRequest = await request.Content!.ReadFromJsonAsync<CharacterBootstrapRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterBootstrapResultV1
                    {
                        CorrelationId = BootstrapRequest!.CorrelationId, Accepted = true, ReasonCode = "stored"
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("snapshot/preview", StringComparison.Ordinal))
            {
                PreviewRequest = await request.Content!.ReadFromJsonAsync<CharacterSnapshotPreviewRequestV1>(
                    cancellationToken: cancellationToken);
                if (noPreview) return new HttpResponseMessage(HttpStatusCode.NotFound);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterSaveSnapshotV1
                    {
                        CorrelationId = PreviewRequest!.CorrelationId, CharacterId = PreviewRequest.CharacterId,
                        LeaseVersion = 1, Revision = 1, Payload = [5, 6, 7]
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("characters/delete", StringComparison.Ordinal))
            {
                DeleteRequest = await request.Content!.ReadFromJsonAsync<CharacterDeletionRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(rejectDeletion ? HttpStatusCode.Conflict : HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterDeletionResultV1
                    {
                        CorrelationId = DeleteRequest!.CorrelationId, Accepted = !rejectDeletion,
                        ReasonCode = rejectDeletion ? "character_in_use" : "deleted"
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("resolve-identity", StringComparison.Ordinal))
            {
                var body = await request.Content!.ReadFromJsonAsync<CharacterIdentityResolveRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterIdentityResolveResultV1
                    {
                        CorrelationId = mismatchCorrelation ? Guid.NewGuid() : body!.CorrelationId,
                        Accepted = !rejectIdentity,
                        ReasonCode = rejectIdentity ? "character_name_conflict" : "resolved",
                        CharacterId = rejectIdentity ? null : 918,
                        LeaseTicket = rejectIdentity ? null : "lj1.signed"
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("renew-character-lease", StringComparison.Ordinal))
            {
                RenewRequest = await request.Content!.ReadFromJsonAsync<CharacterLeaseRenewRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterLeaseRenewResultV1
                    {
                        CorrelationId = RenewRequest!.CorrelationId, Accepted = true, ReasonCode = "renewed",
                        LeaseVersion = RenewRequest.LeaseVersion, ValidUntilUtc = DateTimeOffset.UtcNow.AddMinutes(15)
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("release-character-lease", StringComparison.Ordinal))
            {
                ReleaseRequest = await request.Content!.ReadFromJsonAsync<CharacterLeaseReleaseRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterLeaseReleaseResultV1
                    {
                        CorrelationId = ReleaseRequest!.CorrelationId, Released = true, ReasonCode = "released",
                        LeaseVersion = ReleaseRequest.LeaseVersion
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("snapshot/read", StringComparison.Ordinal))
            {
                SnapshotReadRequest = await request.Content!.ReadFromJsonAsync<CharacterSaveSnapshotReadRequestV1>(
                    cancellationToken: cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterSaveSnapshotV1
                    {
                        CorrelationId = SnapshotReadRequest!.CorrelationId, CharacterId = SnapshotReadRequest.CharacterId,
                        LeaseVersion = SnapshotReadRequest.LeaseVersion, Revision = 7, Payload = [9, 8, 7]
                    })
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("snapshot/write", StringComparison.Ordinal))
            {
                SnapshotWriteRequest = await request.Content!.ReadFromJsonAsync<CharacterSaveSnapshotWriteRequestV1>(
                    cancellationToken: cancellationToken);
                SnapshotWriteRequests.Add(SnapshotWriteRequest!);
                if (remainingSnapshotWriteFailures > 0)
                {
                    remainingSnapshotWriteFailures--;
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CharacterSaveSnapshotWriteResultV1
                    {
                        CorrelationId = SnapshotWriteRequest!.CorrelationId, Accepted = true,
                        ReasonCode = "stored", Revision = SnapshotWriteRequest.Revision
                    })
                };
            }

            AcquireRequest = await request.Content!.ReadFromJsonAsync<CharacterLeaseAcquireRequestV1>(
                cancellationToken: cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new CharacterLeaseAcquireResultV1
                {
                    CorrelationId = AcquireRequest!.CorrelationId, Accepted = true, ReasonCode = "acquired",
                    LeaseVersion = 1, ValidUntilUtc = DateTimeOffset.UtcNow.AddMinutes(15)
                })
            };
        }
    }
}
