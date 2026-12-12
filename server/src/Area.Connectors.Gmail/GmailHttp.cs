using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Gmail;

/// <summary>
/// The Gmail REST calls both nodes share: token resolution, the request itself, and the mapping of
/// every failure to <see cref="PermanentNodeException"/> or <see cref="TransientNodeException"/>,
/// because the engine retries only the transient ones.
/// </summary>
internal sealed class GmailHttp(IHttpClientFactory httpFactory, GmailOptions options)
{
    private const string BaseUrl = "https://gmail.googleapis.com/gmail/v1/users/";

    // Gmail answers in camelCase, unlike the snake_case of the node parameters and outputs.
    private static readonly JsonSerializerOptions GmailJson = new(JsonSerializerDefaults.Web);

    /// <summary>Start of every URL, with the configured account: .../users/me/.</summary>
    public string UserUrl => BaseUrl + Uri.EscapeDataString(options.Account) + "/";

    /// <summary>
    /// The stored connection first, then GMAIL_ACCESS_TOKEN. The fallback exists because the
    /// connection store is not merged yet: until it is, the engine hands every node an accessor
    /// that answers not_connected, and the environment token is the only way to reach a mailbox.
    /// </summary>
    public async Task<string> ResolveTokenAsync(IConnectionAccessor? connection, CancellationToken ct)
    {
        if (connection is not null)
        {
            try
            {
                var token = await connection.GetAccessTokenAsync(ct);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    return token;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // No usable connection: fall through to the environment token.
            }
        }
        return options.AccessToken ?? throw new PermanentNodeException(
            "no_credentials",
            "No Gmail account is connected and GMAIL_ACCESS_TOKEN is not set.");
    }

    /// <summary>GET returning the parsed body, or null on 404 when <paramref name="notFoundIsNull"/> is set.</summary>
    public Task<T?> GetAsync<T>(string url, string token, CancellationToken ct, bool notFoundIsNull = false)
        where T : class =>
        SendAsync<T>(new HttpRequestMessage(HttpMethod.Get, url), token, notFoundIsNull, ct);

    public async Task<T> PostAsync<T>(string url, object body, string token, CancellationToken ct)
        where T : class
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: GmailJson) };
        return (await SendAsync<T>(request, token, notFoundIsNull: false, ct))!;
    }

    private async Task<T?> SendAsync<T>(HttpRequestMessage request, string token, bool notFoundIsNull, CancellationToken ct)
        where T : class
    {
        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            try
            {
                using var response = await httpFactory.CreateClient(GmailConnector.HttpClientName).SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.NotFound && notFoundIsNull)
                {
                    return null;
                }
                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync(ct);
                    throw Classify(response, error);
                }
                return await response.Content.ReadFromJsonAsync<T>(GmailJson, ct)
                    ?? throw new TransientNodeException("Gmail answered an empty body.");
            }
            catch (HttpRequestException e)
            {
                throw new TransientNodeException($"Gmail could not be reached: {e.Message}");
            }
            catch (JsonException e)
            {
                throw new TransientNodeException($"Gmail answered something that is not the expected JSON: {e.Message}");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // HttpClient's own timeout, not the engine stopping us: worth another try.
                throw new TransientNodeException("Gmail did not answer in time.");
            }
        }
    }

    private static Exception Classify(HttpResponseMessage response, string body)
    {
        var status = (int)response.StatusCode;
        var detail = $"Gmail answered {status}: {Shorten(body)}";

        // Google reports a per-user rate limit as a 403, so the body decides before the status does.
        if (status == 429
            || (status == 403 && body.Contains("RateLimitExceeded", StringComparison.OrdinalIgnoreCase)))
        {
            return new TransientNodeException(detail, RetryAfter(response));
        }
        // A 401 means the token is wrong or expired (Gmail's body says "UNAUTHENTICATED"), and a 403
        // that is not a rate limit means the token lacks the scope or the mailbox is shared without
        // permission. Neither fixes itself, so both stop the run instead of being retried forever.
        if (status is 401 or 403)
        {
            return new PermanentNodeException(status == 401 ? "gmail_unauthorized" : "gmail_forbidden", detail);
        }
        return status switch
        {
            400 => new PermanentNodeException("gmail_rejected", detail),
            404 => new PermanentNodeException("gmail_account_unavailable", detail),
            _ => new TransientNodeException(detail),
        };
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } when date > DateTimeOffset.UtcNow => date - DateTimeOffset.UtcNow,
            _ => null,
        };

    // Gmail error bodies are small JSON documents; the cap only keeps a broken proxy page out of the history.
    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300] + "...";
}
