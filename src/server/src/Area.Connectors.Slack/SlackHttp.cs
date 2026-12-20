using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Slack;

/// <summary>
/// The Slack Web API calls both nodes share: the token, the request itself, and the mapping of every
/// failure to <see cref="PermanentNodeException"/> or <see cref="TransientNodeException"/>, because the
/// engine retries only the transient ones.
/// </summary>
internal sealed class SlackHttp(IHttpClientFactory httpFactory)
{
    private const string BaseUrl = "https://slack.com/api/";

    // Slack answers and expects snake_case, like the node parameters, but is read leniently.
    private static readonly JsonSerializerOptions SlackJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>
    /// The user's stored Slack connection. Its own failures pass through untouched: not_connected and
    /// reconnect_required are permanent, a provider that is down is transient, and the engine already
    /// tells them apart.
    /// </summary>
    public static async Task<string> ResolveTokenAsync(IConnectionAccessor connection, CancellationToken ct)
    {
        var token = await connection.GetAccessTokenAsync(ct);
        return string.IsNullOrWhiteSpace(token)
            ? throw new PermanentNodeException("not_connected", "No Slack account is connected.")
            : token;
    }

    /// <summary>
    /// The newest messages of a channel, newest first; one call, at most <paramref name="limit"/> messages.
    /// With <paramref name="oldest"/>, only messages from that timestamp on: inclusive, so that a message
    /// sharing the cursor's exact timestamp is still returned and the cursor can tell whether it was seen.
    /// </summary>
    public Task<SlackHistory> HistoryAsync(string channelId, int limit, string? oldest, string token, CancellationToken ct)
    {
        var query = $"conversations.history?channel={Uri.EscapeDataString(channelId)}&limit={limit}";
        if (oldest is not null)
        {
            query += $"&oldest={Uri.EscapeDataString(oldest)}&inclusive=true";
        }
        return SendAsync<SlackHistory>(
            new HttpRequestMessage(HttpMethod.Get, BaseUrl + query), token, history => history.Messages is not null, ct);
    }

    public Task<SlackPosted> PostMessageAsync(string channelId, string text, string? threadTs, string token, CancellationToken ct) =>
        SendAsync<SlackPosted>(
            new HttpRequestMessage(HttpMethod.Post, BaseUrl + "chat.postMessage")
            {
                // A null thread_ts is left out: Slack reads an empty one as a thread that does not exist.
                Content = JsonContent.Create(
                    threadTs is null
                        ? (object)new { channel = channelId, text }
                        : new { channel = channelId, text, thread_ts = threadTs },
                    options: SlackJson),
            },
            token,
            posted => !string.IsNullOrEmpty(posted.Ts),
            ct);

    // Slack answers 200 OK to most failures: the body's "ok" decides, never the status alone.
    private async Task<T> SendAsync<T>(HttpRequestMessage request, string token, Func<T, bool> wellFormed, CancellationToken ct)
        where T : class
    {
        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            try
            {
                using var response = await httpFactory.CreateClient(SlackConnector.HttpClientName).SendAsync(request, ct);
                var text = await response.Content.ReadAsStringAsync(ct);
                var status = (int)response.StatusCode;

                // Slack allows roughly one posted message per second and limits the history calls per minute;
                // it answers 429 with Retry-After (or ok:false "ratelimited"), and a 5xx is its own trouble.
                if (status == 429 || status >= 500)
                {
                    throw new TransientNodeException($"Slack answered {status}: {Shorten(text)}", RetryAfter(response));
                }

                var (ok, error, needed) = ReadEnvelope(text);
                if (ok is null)
                {
                    throw new TransientNodeException($"Slack answered something that is not the expected JSON: {Shorten(text)}");
                }
                if (ok == false)
                {
                    throw Classify(error, needed, RetryAfter(response));
                }

                T? parsed;
                try
                {
                    parsed = JsonSerializer.Deserialize<T>(text, SlackJson);
                }
                catch (JsonException)
                {
                    parsed = null;
                }
                return parsed is not null && wellFormed(parsed)
                    ? parsed
                    : throw new TransientNodeException($"Slack answered something that is not the expected JSON: {Shorten(text)}");
            }
            catch (HttpRequestException e)
            {
                throw new TransientNodeException($"Slack could not be reached: {e.Message}");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // HttpClient's own timeout, not the engine stopping us: worth another try.
                throw new TransientNodeException("Slack did not answer in time.");
            }
        }
    }

    private static Exception Classify(string? error, string? needed, TimeSpan? retryAfter)
    {
        var detail = $"Slack answered ok:false, error {error ?? "(none)"}.";
        return error switch
        {
            // The connection is dead, and Slack issues no refresh token for it: connecting again is the only way out.
            "invalid_auth" or "not_authed" or "token_revoked" or "account_inactive" => new PermanentNodeException(
                "slack_unauthorized", $"{detail} Connect Slack again from the Services page."),
            "missing_scope" => new PermanentNodeException(
                "slack_missing_scope",
                $"{detail} The token was issued without the scope this node needs"
                + (string.IsNullOrEmpty(needed) ? "" : $" ({needed})")
                + ": connect Slack again with that scope granted."),
            "channel_not_found" => new PermanentNodeException(
                "slack_channel_not_found",
                $"{detail} Slack does not know the channel given as channel_id, or the connected account cannot see it."),
            "not_in_channel" => new PermanentNodeException(
                "slack_not_in_channel",
                $"{detail} The connected Slack app is not a member of the channel given as channel_id: invite it there."),
            "thread_not_found" => new PermanentNodeException(
                "slack_thread_not_found",
                $"{detail} Slack does not know the message given as thread_ts in that channel."),
            "ratelimited" => new TransientNodeException(detail, retryAfter),
            "internal_error" or "service_unavailable" => new TransientNodeException(detail),
            _ => new PermanentNodeException("slack_rejected", detail),
        };
    }

    // {"ok":false,"error":"...","needed":"..."}. Ok is null when the body is not a JSON object with a boolean "ok".
    private static (bool? Ok, string? Error, string? Needed) ReadEnvelope(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("ok", out var ok)
                || ok.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return (null, null, null);
            }
            return (ok.GetBoolean(), Text(root, "error"), Text(root, "needed"));
        }
        catch (JsonException)
        {
            return (null, null, null);
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } when date > DateTimeOffset.UtcNow => date - DateTimeOffset.UtcNow,
            _ => null,
        };

    // Slack bodies are small JSON documents; the cap only keeps a broken proxy page out of the history.
    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300] + "...";
}

internal sealed record SlackHistory(IReadOnlyList<SlackMessage>? Messages);

internal sealed record SlackMessage(string? Ts, string? User, string? BotId, string? Text, string? ThreadTs);

internal sealed record SlackPosted(string? Channel, string? Ts, string? Permalink);
