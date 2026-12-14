using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using LibreLancer;

namespace LibreLancer.Net;

// The gateway allows only one live session per account. A client that exits without
// telling the gateway keeps the account locked out until the session expires, so the
// login is remembered here and revoked on the way out.
public static class ClientSession
{
    private static readonly object Gate = new();
    private static Uri? gateway;
    private static string? accessToken;

    public static void Record(Uri gatewayUri, string token)
    {
        lock (Gate)
        {
            gateway = gatewayUri;
            accessToken = token;
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            gateway = null;
            accessToken = null;
        }
    }

    /// <summary>
    /// Best-effort logout with a hard time limit: a client that is shutting down must
    /// never hang on the network, and an already revoked or expired session is fine.
    /// </summary>
    public static bool TryRevoke(TimeSpan timeout, HttpMessageHandler? handler = null)
    {
        Uri? target;
        string? token;
        lock (Gate)
        {
            target = gateway;
            token = accessToken;
            gateway = null;
            accessToken = null;
        }

        if (target is null || string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var task = Task.Run(async () =>
            {
                using var http = handler is null
                    ? new HttpClient { Timeout = timeout }
                    : new HttpClient(handler, disposeHandler: false) { Timeout = timeout };
                using var request = new HttpRequestMessage(
                    HttpMethod.Post, new Uri(target, "/api/v1/auth/logout"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await http.SendAsync(request).ConfigureAwait(false);
                return response.IsSuccessStatusCode;
            });
            if (!task.Wait(timeout))
            {
                FLLog.Warning("Gateway", "Logout timed out; the session will expire on its own");
                return false;
            }
            if (!task.Result)
                FLLog.Warning("Gateway", "Logout was not accepted; the session will expire on its own");
            return task.Result;
        }
        catch (Exception ex)
        {
            FLLog.Warning("Gateway", $"Logout failed: {ex.GetBaseException().Message}");
            return false;
        }
    }
}