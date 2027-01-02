using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Area.Infrastructure.OAuth;

namespace Area.Api.Tests;

/// <summary>One call the app made to the fake provider.</summary>
public sealed record FakeCall(
    string Path, IReadOnlyDictionary<string, string> Form, string? Authorization, string? UserAgent = null);

/// <summary>
/// Stands in for the provider's token and userinfo endpoints: an HttpMessageHandler, so there is no
/// port and no network. Each endpoint has a responder tests can replace; calls are recorded.
/// </summary>
public sealed class FakeOAuthServer : HttpMessageHandler
{
    public const string AuthorizeUrl = "https://fake.test/authorize";
    public const string TokenUrl = "https://fake.test/token";
    public const string UserInfoUrl = "https://fake.test/userinfo";
    public const string RevokeUrl = "https://fake.test/revoke";
    public const string RedirectUri = "http://localhost:8080/connections/callback";

    private readonly List<FakeCall> _calls = [];

    public Func<FakeCall, Task<HttpResponseMessage>> OnToken { get; set; } = _ => Task.FromResult(
        Json(HttpStatusCode.OK, new
        {
            access_token = "at-1",
            refresh_token = "rt-1",
            expires_in = 3600,
            scope = "read write",
        }));

    public Func<FakeCall, Task<HttpResponseMessage>> OnUserInfo { get; set; } = _ => Task.FromResult(
        Json(HttpStatusCode.OK, new { email = "octo@example.com", sub = "42" }));

    /// <summary>The revocation endpoint answers 200 with an empty object, which is what Google does.</summary>
    public Func<FakeCall, Task<HttpResponseMessage>> OnRevoke { get; set; } = _ => Task.FromResult(
        Json(HttpStatusCode.OK, new { }));

    public IReadOnlyList<FakeCall> Calls
    {
        get
        {
            lock (_calls)
            {
                return _calls.ToArray();
            }
        }
    }

    public IReadOnlyList<FakeCall> TokenCalls => Calls.Where(c => c.Path == "/token").ToArray();

    public IReadOnlyList<FakeCall> RevokeCalls => Calls.Where(c => c.Path == "/revoke").ToArray();

    /// <summary>The provider as the app sees it: endpoints on fake.test, serving the service of the same id.</summary>
    public static OAuthProvider Provider(
        string id = "fake", string? userInfo = UserInfoUrl, string? revoke = RevokeUrl) => new(
        id, id, AuthorizeUrl, TokenUrl, userInfo, revoke, "client-123", "secret-xyz", RedirectUri, "read write",
        new Dictionary<string, string>());

    public OAuthTokenClient Client() => new(new HttpClient(this));

    public static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var form = new Dictionary<string, string>();
        if (request.Content is not null)
        {
            var parsed = HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync(ct));
            foreach (var key in parsed.AllKeys.OfType<string>())
            {
                form[key] = parsed[key]!;
            }
        }
        var call = new FakeCall(
            request.RequestUri!.AbsolutePath, form, request.Headers.Authorization?.ToString(),
            request.Headers.UserAgent.ToString());
        lock (_calls)
        {
            _calls.Add(call);
        }
        return call.Path switch
        {
            "/token" => await OnToken(call),
            "/userinfo" => await OnUserInfo(call),
            "/revoke" => await OnRevoke(call),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }
}
