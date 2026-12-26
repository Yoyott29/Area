using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Area.Connectors.Tests;

/// <summary>Stands in for slack.com/api: records every request and answers from a script.</summary>
public sealed class FakeSlack : HttpMessageHandler, IHttpClientFactory
{
    public sealed record Recorded(HttpMethod Method, Uri Uri, string? Authorization, string? ContentType, string? Body)
    {
        public JsonElement Json => JsonDocument.Parse(Body!).RootElement;

        public string? Query(string name) =>
            Uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair[0] == name)
                .Select(pair => System.Net.WebUtility.UrlDecode(pair[1]))
                .FirstOrDefault();
    }

    private readonly Func<HttpRequestMessage, HttpResponseMessage> respond;

    public FakeSlack(Func<HttpRequestMessage, HttpResponseMessage> respond) => this.respond = respond;

    public List<Recorded> Requests { get; } = [];

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Read the body now: the caller disposes the request once the call returns.
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add(new Recorded(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            request.Content?.Headers.ContentType?.MediaType,
            body));
        return respond(request);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>What Slack says for most failures: a 200 whose body is {"ok":false,"error":"..."}.</summary>
    public static HttpResponseMessage Error(string error, HttpStatusCode status = HttpStatusCode.OK) =>
        Json(JsonSerializer.Serialize(new { ok = false, error }), status);

    public static HttpResponseMessage Posted(string channel, string ts, string? permalink = null) =>
        Json(JsonSerializer.Serialize(new { ok = true, channel, ts, message = new { type = "message", text = "x", ts }, permalink }));
}

/// <summary>A channel the fake Slack serves: newest first, honouring limit, oldest and inclusive like conversations.history.</summary>
public sealed class FakeChannel
{
    public sealed record Message(string Ts, string? User = "U0123", string? BotId = null, string Text = "hello", string? ThreadTs = null);

    public List<Message> Messages { get; } = [];

    public FakeSlack Slack { get; }

    public FakeChannel() => Slack = new FakeSlack(Answer);

    public Message Add(string ts, string? user = "U0123", string? botId = null, string text = "hello", string? threadTs = null)
    {
        var message = new Message(ts, user, botId, text, threadTs);
        Messages.Add(message);
        return message;
    }

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var recorded = Slack!.Requests[^1];
        var limit = int.Parse(recorded.Query("limit")!, CultureInfo.InvariantCulture);
        var oldest = recorded.Query("oldest") is { } o ? decimal.Parse(o, CultureInfo.InvariantCulture) : (decimal?)null;
        var inclusive = recorded.Query("inclusive") == "true";

        var messages = Messages
            .Where(m => oldest is null
                || decimal.Parse(m.Ts, CultureInfo.InvariantCulture) > oldest
                || (inclusive && decimal.Parse(m.Ts, CultureInfo.InvariantCulture) == oldest))
            .OrderByDescending(m => decimal.Parse(m.Ts, CultureInfo.InvariantCulture))
            .Take(limit)
            .Select(Render);
        return FakeSlack.Json(JsonSerializer.Serialize(new
        {
            ok = true,
            channel = new { id = recorded.Query("channel") },
            has_more = false,
            messages,
            response_metadata = new { },
        }));
    }

    // Slack leaves out a field a message does not have.
    private static Dictionary<string, object> Render(Message message)
    {
        var json = new Dictionary<string, object> { ["type"] = "message", ["text"] = message.Text, ["ts"] = message.Ts };
        if (message.User is not null)
        {
            json["user"] = message.User;
        }
        if (message.BotId is not null)
        {
            json["bot_id"] = message.BotId;
        }
        if (message.ThreadTs is not null)
        {
            json["thread_ts"] = message.ThreadTs;
        }
        return json;
    }
}
