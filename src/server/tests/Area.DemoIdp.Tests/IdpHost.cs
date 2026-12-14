using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Area.DemoIdp.Tests;

/// <summary>A clock the test moves by hand.</summary>
public sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>
/// The IdP hosted in process, configured through the same settings the container reads from its environment.
/// Plays the browser too: it reads the consent form back and submits it, as a person's browser would.
/// </summary>
public sealed class IdpHost : IDisposable
{
    public const string ClientId = "test-client";
    public const string ClientSecret = "test-secret";
    public const string RedirectUri = "http://localhost:8080/connections/callback";
    public const string OtherRedirectUri = "http://192.168.1.20:8080/connections/callback";

    private readonly WebApplicationFactory<Program> _factory;

    public IdpHost()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("DEMO_IDP_CLIENT_ID", ClientId)
                .UseSetting("DEMO_IDP_CLIENT_SECRET", ClientSecret)
                .UseSetting("DEMO_IDP_REDIRECT_URIS", $"{RedirectUri}, {OtherRedirectUri}")
                .UseSetting("DEMO_IDP_ACCOUNT_EMAIL", "demo.user@example.test")
                .UseSetting("DEMO_IDP_ACCOUNT_NAME", "Demo User");
            host.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        });
        Http = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public ManualClock Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

    public HttpClient Http { get; }

    public void Dispose()
    {
        Http.Dispose();
        _factory.Dispose();
    }

    public static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string ChallengeOf(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string AuthorizePath(
        string challenge, string state = "state-1", string clientId = ClientId, string redirectUri = RedirectUri,
        string responseType = "code", string method = "S256", string scope = "demo.read")
    {
        var query = new List<string>
        {
            $"response_type={Uri.EscapeDataString(responseType)}",
            $"client_id={Uri.EscapeDataString(clientId)}",
            $"redirect_uri={Uri.EscapeDataString(redirectUri)}",
            $"scope={Uri.EscapeDataString(scope)}",
            $"code_challenge={Uri.EscapeDataString(challenge)}",
            $"code_challenge_method={Uri.EscapeDataString(method)}",
        };
        if (state.Length > 0)
        {
            query.Add($"state={Uri.EscapeDataString(state)}");
        }
        return "/authorize?" + string.Join('&', query);
    }

    /// <summary>GET /authorize then read the hidden fields of the page: what the browser would submit.</summary>
    public async Task<Dictionary<string, string>> ConsentFormAsync(string challenge, string state = "state-1")
    {
        var page = await Http.GetAsync(AuthorizePath(challenge, state));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return ReadFields(await page.Content.ReadAsStringAsync());
    }

    public static Dictionary<string, string> ReadFields(string html) =>
        Regex.Matches(html, "<input type=\"hidden\" name=\"([a-z_]+)\" value=\"([^\"]*)\">")
            .ToDictionary(m => m.Groups[1].Value, m => WebUtility.HtmlDecode(m.Groups[2].Value));

    public Task<HttpResponseMessage> ConsentAsync(IDictionary<string, string> fields, string decision = "approve") =>
        Http.PostAsync("/authorize/consent", new FormUrlEncodedContent(
            fields.Append(new KeyValuePair<string, string>("decision", decision))));

    /// <summary>Walks authorize and consent, and returns the code the redirect carries.</summary>
    public async Task<string> ApprovedCodeAsync(string challenge, string state = "state-1")
    {
        var response = await ConsentAsync(await ConsentFormAsync(challenge, state));
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        return HttpUtility.ParseQueryString(response.Headers.Location!.Query)["code"]!;
    }

    public Task<HttpResponseMessage> TokenAsync(Dictionary<string, string> fields) =>
        Http.PostAsync("/token", new FormUrlEncodedContent(fields));

    public Task<HttpResponseMessage> ExchangeAsync(
        string code, string verifier, string redirectUri = RedirectUri, string clientId = ClientId,
        string clientSecret = ClientSecret) =>
        TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = verifier,
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret,
        });

    public Task<HttpResponseMessage> RefreshAsync(string refreshToken, string clientSecret = ClientSecret) =>
        TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = ClientId,
            ["client_secret"] = clientSecret,
        });

    public Task<HttpResponseMessage> UserInfoAsync(string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/userinfo");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }
        return Http.SendAsync(request);
    }

    /// <summary>The whole flow up to a token answer: authorize, approve, exchange.</summary>
    public async Task<JsonNode> TokensAsync()
    {
        var verifier = NewVerifier();
        var code = await ApprovedCodeAsync(ChallengeOf(verifier));
        var response = await ExchangeAsync(code, verifier);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    public static async Task<JsonNode> JsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
