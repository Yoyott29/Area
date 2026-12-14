extern alias idp;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// The real API against the demo identity provider, both hosted in this process: no port, no network.
/// The API's token client is handed an HttpClient that talks straight to the IdP's test server, and the
/// test plays the browser between the two. Only the PostgreSQL container (like every Integration test) is real.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DemoIdpFlowTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>, IDisposable
{
    private const string ClientId = "area-demo";
    private const string ClientSecret = "area-demo-secret";
    private const string RedirectUri = "http://localhost:8080/connections/callback";

    private readonly WebApplicationFactory<idp::Program> _idp = new WebApplicationFactory<idp::Program>()
        .WithWebHostBuilder(host => host
            .UseSetting("DEMO_IDP_CLIENT_ID", ClientId)
            .UseSetting("DEMO_IDP_CLIENT_SECRET", ClientSecret)
            .UseSetting("DEMO_IDP_REDIRECT_URIS", RedirectUri)
            .UseSetting("DEMO_IDP_ACCOUNT_EMAIL", "demo.user@example.test"));

    public void Dispose() => _idp.Dispose();

    [Fact]
    public async Task The_flow_walked_by_a_browser_lands_one_row_whose_access_token_decrypts_back()
    {
        await using var apiHost = api.Factory.WithWebHostBuilder(host =>
        {
            host.UseSetting("Area:OAuth:demo:ServiceId", "gmail")
                .UseSetting("Area:OAuth:demo:ClientId", ClientId)
                .UseSetting("Area:OAuth:demo:ClientSecret", ClientSecret)
                .UseSetting("Area:OAuth:demo:RedirectUri", RedirectUri)
                .UseSetting("Area:OAuth:demo:AuthorizationEndpoint", "http://localhost:8090/authorize")
                .UseSetting("Area:OAuth:demo:TokenEndpoint", "http://idp:8090/token")
                .UseSetting("Area:OAuth:demo:UserInfoEndpoint", "http://idp:8090/userinfo")
                .UseSetting("Area:OAuth:demo:Scopes", "demo.read");
            host.ConfigureTestServices(services => services.AddSingleton(new OAuthTokenClient(_idp.CreateClient())));
        });
        var (client, userId) = await LoggedInAsync(apiHost);
        var browser = _idp.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // 1. The app says where to send the browser.
        var started = (await client.GetFromJsonAsync<AuthorizationStartResponse>("/connections/gmail/start"))!;
        var authorize = new Uri(started.AuthorizationUrl);
        Assert.Equal("http://localhost:8090/authorize", authorize.GetLeftPart(UriPartial.Path));

        // 2. The browser opens it: a consent page, whose form it submits as it stands.
        var page = await browser.GetAsync(authorize.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains(">Autoriser</button>", html);
        var fields = Regex.Matches(html, "<input type=\"hidden\" name=\"([a-z_]+)\" value=\"([^\"]*)\">")
            .ToDictionary(m => m.Groups[1].Value, m => WebUtility.HtmlDecode(m.Groups[2].Value));
        fields["decision"] = "approve";

        // 3. The consent redirects to the API's callback with a code and the state it issued.
        var consent = await browser.PostAsync("/authorize/consent", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Found, consent.StatusCode);
        var callback = consent.Headers.Location!;
        Assert.Equal(RedirectUri, callback.GetLeftPart(UriPartial.Path));

        // 4. The browser follows it; the API trades the code, with the real PKCE verifier it stored.
        var connected = await apiHost.CreateClient().GetAsync(callback.PathAndQuery);

        Assert.Equal(HttpStatusCode.OK, connected.StatusCode);
        var body = await connected.Content.ReadAsStringAsync();
        var answer = JsonNode.Parse(body)!;
        Assert.Equal("gmail", (string?)answer["serviceId"]);
        Assert.Equal("demo.user@example.test", (string?)answer["externalAccount"]);
        Assert.Equal("active", (string?)answer["status"]);
        Assert.DoesNotContain("access_token", body);

        // 5. Exactly one row, and its stored access token is the one the IdP issued: it opens userinfo.
        await using var db = new AreaDb(new DbContextOptionsBuilder<AreaDb>()
            .UseNpgsql(apiHost.Services.GetRequiredService<AreaDataOptions>().ConnectionString).Options);
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("gmail", row.ServiceId);
        Assert.Equal("demo.user@example.test", row.ExternalAccount);
        Assert.Equal("active", row.Status);
        Assert.Equal("demo.read", row.Scopes);
        Assert.NotNull(row.RefreshTokenEnc);
        var protector = apiHost.Services.GetRequiredService<TokenProtector>();
        var access = protector.ReadAccessToken(row);
        Assert.DoesNotContain(access, Encoding.Latin1.GetString(row.AccessTokenEnc));
        using var userinfo = new HttpRequestMessage(HttpMethod.Get, "/userinfo");
        userinfo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var info = await browser.SendAsync(userinfo);
        Assert.Equal(HttpStatusCode.OK, info.StatusCode);
        Assert.Equal("demo.user@example.test", (string?)JsonNode.Parse(await info.Content.ReadAsStringAsync())!["email"]);
        Assert.False(await db.OAuthStates.AnyAsync(s => s.UserId == userId));
    }

    private static async Task<(HttpClient Client, Guid UserId)> LoggedInAsync(WebApplicationFactory<Program> host)
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = host.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse")))
            .EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var me = (await client.GetFromJsonAsync<UserResponse>("/me"))!;
        return (client, me.Id);
    }
}
