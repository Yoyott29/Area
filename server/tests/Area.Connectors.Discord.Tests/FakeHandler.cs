using System.Net;

namespace Area.Connectors.Discord.Tests;

/// <summary>What the node sent, copied at send time because the request is disposed afterwards.</summary>
internal sealed record SentRequest(
    HttpMethod Method, Uri Uri, string? Authorization, string? Accept, string? UserAgent, string? ContentType, string? Body);

/// <summary>Answers every request with the next scripted response and keeps what was sent.</summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<SentRequest> Sent { get; } = [];

    public FakeHandler(HttpStatusCode status, string body = "")
        : this(_ => new HttpResponseMessage(status) { Content = new StringContent(body) })
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Sent.Add(new SentRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            request.Headers.Accept.ToString(),
            request.Headers.UserAgent.ToString(),
            request.Content?.Headers.ContentType?.MediaType,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
        return answer(request);
    }
}
