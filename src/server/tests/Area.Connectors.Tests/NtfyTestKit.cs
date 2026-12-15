using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.Ntfy;

namespace Area.Connectors.Tests;

/// <summary>Fake ntfy server and helpers shared by the ntfy tests.</summary>
internal static class NtfyTestKit
{
    public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            // A real handler stops on a cancelled token; the fake has to as well.
            ct.ThrowIfCancellationRequested();
            Requests.Add(request);
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return answer(request);
        }
    }

    public static HttpResponseMessage Ok(HttpRequestMessage _) =>
        new(HttpStatusCode.OK) { Content = new StringContent("""{"id":"abc123","event":"message"}""") };

    public static Func<HttpRequestMessage, HttpResponseMessage> Status(int code, string body = "") =>
        _ => new((HttpStatusCode)code) { Content = new StringContent(body) };

    public static SendNotificationReaction Reaction(FakeHandler handler, string server = "https://ntfy.test/") =>
        new(new HttpClient(handler) { BaseAddress = new Uri(server) });

    public static SendPriorityNotificationReaction PriorityReaction(FakeHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://ntfy.test/") });

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    public static string Parameters(string topic, string message, string? title = null) =>
        JsonSerializer.Serialize(new Dictionary<string, string?> { ["topic"] = topic, ["title"] = title, ["message"] = message });

    public static Task<JsonObject> Run(
        IReactionNode reaction, string parameters, string key = "run1:node1", CancellationToken ct = default) =>
        reaction.ExecuteAsync(new ReactionContext(Guid.NewGuid(), key, Json(parameters), null!), ct);
}
