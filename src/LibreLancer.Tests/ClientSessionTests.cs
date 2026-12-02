using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Net;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ClientSessionTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, Uri Uri, string? Authorization)> Requests = new();
        private readonly HttpStatusCode status;

        public RecordingHandler(HttpStatusCode status) => this.status = status;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString()));
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    [Fact]
    public void TryRevokeWithoutLoginDoesNothing()
    {
        ClientSession.Clear();
        var handler = new RecordingHandler(HttpStatusCode.NoContent);
        Assert.False(ClientSession.TryRevoke(TimeSpan.FromSeconds(1), handler));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void TryRevokePostsTheLogoutWithBearerToken()
    {
        ClientSession.Clear();
        var handler = new RecordingHandler(HttpStatusCode.NoContent);
        ClientSession.Record(new Uri("https://gateway.example.test/"), "token-value");

        Assert.True(ClientSession.TryRevoke(TimeSpan.FromSeconds(1), handler));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://gateway.example.test/api/v1/auth/logout", request.Uri.ToString());
        Assert.Equal("Bearer token-value", request.Authorization);
    }

    [Fact]
    public void TryRevokeForgetsTheSessionEvenWhenTheGatewayRejectsIt()
    {
        ClientSession.Clear();
        var handler = new RecordingHandler(HttpStatusCode.Unauthorized);
        ClientSession.Record(new Uri("https://gateway.example.test/"), "expired-token");

        Assert.False(ClientSession.TryRevoke(TimeSpan.FromSeconds(1), handler));

        // A second attempt must not reuse the token that the gateway refused.
        var second = new RecordingHandler(HttpStatusCode.NoContent);
        Assert.False(ClientSession.TryRevoke(TimeSpan.FromSeconds(1), second));
        Assert.Empty(second.Requests);
    }
}
