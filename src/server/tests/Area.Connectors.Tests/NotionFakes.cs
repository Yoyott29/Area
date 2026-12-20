using System.Net;
using System.Text;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Tests;

/// <summary>Stands in for api.notion.com: records every request and answers from a script.</summary>
public sealed class FakeNotion : HttpMessageHandler, IHttpClientFactory
{
    public sealed record Recorded(HttpMethod Method, Uri Uri, string? Authorization, string? Version, string? Accept, string? Body)
    {
        public JsonElement Json => JsonDocument.Parse(Body!).RootElement;
    }

    private readonly Func<HttpRequestMessage, HttpResponseMessage> respond;

    public FakeNotion(Func<HttpRequestMessage, HttpResponseMessage> respond) => this.respond = respond;

    public List<Recorded> Requests { get; } = [];

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Read the body now: the caller disposes the request once the call returns.
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        request.Headers.TryGetValues("Notion-Version", out var version);
        Requests.Add(new Recorded(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            version?.SingleOrDefault(),
            request.Headers.Accept.SingleOrDefault()?.ToString(),
            body));
        return respond(request);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>A Notion error body: {"object":"error","status":...,"code":"...","message":"..."}.</summary>
    public static HttpResponseMessage Error(HttpStatusCode status, string code, string message = "Something went wrong.") =>
        Json(JsonSerializer.Serialize(new { @object = "error", status = (int)status, code, message }), status);
}

/// <summary>An accessor whose provider is down: the engine turns that into a transient exception.</summary>
public sealed class ProviderDown : IConnectionAccessor
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
        throw new TransientNodeException("The provider could not be reached.");
}
