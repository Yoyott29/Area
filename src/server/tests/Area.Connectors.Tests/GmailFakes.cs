using System.Net;
using System.Text;
using Area.Abstractions;

namespace Area.Connectors.Tests;

/// <summary>Stands in for gmail.googleapis.com: records every request and answers from a script.</summary>
public sealed class FakeGmail : HttpMessageHandler, IHttpClientFactory
{
    public sealed record Recorded(HttpMethod Method, Uri Uri, string? Authorization, string? Body);

    private readonly Func<HttpRequestMessage, HttpResponseMessage> respond;

    public FakeGmail(Func<HttpRequestMessage, HttpResponseMessage> respond) => this.respond = respond;

    public List<Recorded> Requests { get; } = [];

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Read the body now: the caller disposes the request once the call returns.
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add(new Recorded(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), body));
        return respond(request);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>What the engine hands a node whose user has not connected the service: it always refuses.</summary>
public sealed class NotConnected : IConnectionAccessor
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
        throw new PermanentNodeException("not_connected", "No connected account.");
}

/// <summary>A stored connection that hands out a fixed token.</summary>
public sealed class Connected(string token) : IConnectionAccessor
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult(token);
}
