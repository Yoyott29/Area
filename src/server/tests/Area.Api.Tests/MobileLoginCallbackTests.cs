using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;
using Area.Api.Endpoints;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// The address the phone app is sent back to after an identity provider: what is accepted for it, what stops
/// the start, and that a web page is still held to the stricter rule. No database, no network.
/// </summary>
public sealed class MobileLoginCallbackTests
{
    private const string Web = "Area:Web:LoginCallbackUrl";
    private const string WebList = "Area:Web:LoginCallbackUrls";
    private const string Mobile = "Area:Mobile:LoginCallbackUrl";

    private static LoginProviders From(params (string Key, string Value)[] settings) =>
        LoginProviders.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(settings.Select(s => KeyValuePair.Create(s.Key, (string?)s.Value)))
            {
                ["Area:Login:fake:ClientId"] = "id",
                ["Area:Login:fake:ClientSecret"] = "secret",
                ["Area:Login:fake:RedirectUri"] = "http://localhost:8080/auth/oidc/callback",
                ["Area:Login:fake:AuthorizationEndpoint"] = "https://idp.test/authorize",
                ["Area:Login:fake:TokenEndpoint"] = "https://idp.test/token",
                ["Area:Login:fake:UserInfoEndpoint"] = "https://idp.test/userinfo",
            })
            .Build());

    [Theory]
    // A custom scheme the app registers with the platform, and an Android App Link, which is plain https.
    [InlineData("area://login/callback")]
    [InlineData("com.area.app://login/callback")]
    [InlineData("https://area.example.com/login/callback")]
    // A scheme the platform hands to another app (ftp:, file:) is accepted too: the value comes from the
    // server's own configuration and is checked at start, so what matters is that it is an absolute address.
    [InlineData("ftp://app.example.com/login/callback")]
    [InlineData("http://localhost:8081/login/callback")]
    public void An_app_scheme_an_https_link_and_a_local_http_address_are_accepted(string url)
    {
        var providers = From((Web, "http://localhost:8081/login/callback"), (Mobile, url));

        Assert.Equal(url, providers.MobileCallbackUrl);
        Assert.Equal("http://localhost:8081/login/callback", providers.WebCallbackUrl);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("/login/callback")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:login@example.com")]
    [InlineData("http://192.168.1.20:8082/login/callback")]
    // No host of its own, and a fragment would collide with the one-time code written into the fragment.
    [InlineData("area:login/callback")]
    [InlineData("area://host/callback#early")]
    public void A_bad_app_address_stops_the_start_and_names_the_setting_the_value_and_the_rule(string url)
    {
        var error = Assert.Throws<InvalidOperationException>(() => From(
            (Web, "http://localhost:8081/login/callback"), (Mobile, url)));

        Assert.Contains("provider 'fake'", error.Message);
        Assert.Contains("mobile callback URL", error.Message);
        Assert.Contains($"'{url}'", error.Message);
        Assert.Contains($"({Mobile})", error.Message);
    }

    [Fact]
    public void The_message_for_a_scheme_refusal_says_what_an_app_address_must_look_like()
    {
        var error = Assert.Throws<InvalidOperationException>(() => From(
            (Web, "http://localhost:8081/login/callback"), (Mobile, "javascript:alert(1)")));

        Assert.EndsWith("must use https, http on localhost or 127.0.0.1, or an app scheme with a host, such as area://login/callback.", error.Message);
    }

    [Fact]
    public void No_app_address_is_fine_and_leaves_the_stack_started_as_before()
    {
        var providers = From((Web, "http://localhost:8081/login/callback"));

        Assert.Null(providers.MobileCallbackUrl);
        Assert.Equal("http://localhost:8081/login/callback", providers.CallbackFor(LoginClients.Web));
        Assert.Null(providers.CallbackFor(LoginClients.Mobile));
    }

    [Fact]
    public void An_app_scheme_stays_refused_for_a_web_page_so_the_existing_rule_is_not_loosened()
    {
        var error = Assert.Throws<InvalidOperationException>(() => From((WebList, "area://login/callback")));

        Assert.Contains("web callback URL", error.Message);
        Assert.Contains("must use https, or http on localhost or 127.0.0.1.", error.Message);
    }

    [Fact]
    public void With_no_provider_on_the_app_address_is_not_checked_either()
    {
        var providers = LoginProviders.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [Mobile] = "http://192.168.1.20:8082/login/callback" })
            .Build());

        Assert.Empty(providers.Ids);
        Assert.Null(providers.MobileCallbackUrl);
    }

    [Theory]
    [InlineData(null, "web")]
    [InlineData("", "web")]
    [InlineData("web", "web")]
    [InlineData("mobile", "mobile")]
    [InlineData(" Mobile ", "mobile")]
    public void Only_two_client_names_are_read_and_an_empty_one_means_web(string? sent, string expected)
    {
        Assert.Equal(expected, LoginClients.Normalize(sent));
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("ANDROID")]
    [InlineData("area")]
    public void Any_other_client_name_is_refused(string sent)
    {
        Assert.Null(LoginClients.Normalize(sent));
    }
}

/// <summary>
/// The same sign-in on a real host, asked for by the app: the address it is told, where the provider's
/// redirect sends it, and that the web flow is untouched when nothing asks for the app.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MobileLoginRedirectTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string LoginCallback = "http://localhost:8080/auth/oidc/callback";
    private const string WebCallback = "http://localhost:8081/login/callback";
    private const string AppCallback = "area://login/callback";

    private readonly FakeOAuthServer _provider = new();

    /// <summary>A host with the app address configured, plus one without it.</summary>
    private WebApplicationFactory<Program> Host(bool withAppAddress = true)
    {
        var host = api.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Area:Login:fake:ClientId", "client-123")
                .UseSetting("Area:Login:fake:ClientSecret", "secret-xyz")
                .UseSetting("Area:Login:fake:RedirectUri", LoginCallback)
                .UseSetting("Area:Login:fake:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
                .UseSetting("Area:Login:fake:TokenEndpoint", FakeOAuthServer.TokenUrl)
                .UseSetting("Area:Login:fake:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl)
                .UseSetting("Area:Login:fake:Scopes", "openid email")
                .UseSetting("Area:Web:LoginCallbackUrl", WebCallback);
            if (withAppAddress)
            {
                builder.UseSetting("Area:Mobile:LoginCallbackUrl", AppCallback);
            }

            builder.ConfigureTestServices(services => services.AddSingleton(_provider.Client()));
        });
        return host;
    }

    private static async Task<LoginStartResponse> StartAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<LoginStartResponse>($"/auth/oidc/fake/start{query}"))!;

    private static string StateOf(LoginStartResponse started) =>
        HttpUtility.ParseQueryString(new Uri(started.AuthorizationUrl).Query)["state"]!;

    private void Identity(string subject, string email) =>
        _provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { sub = subject, email, email_verified = true }));

    private async Task<Uri> CallbackAsync(HttpClient browser, string query)
    {
        var response = await browser.GetAsync($"/auth/oidc/callback?{query}");
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        return response.Headers.Location!;
    }

    [Fact]
    public async Task The_app_asks_for_its_own_return_address_and_the_web_browser_asks_for_nothing()
    {
        using var host = Host();

        var mobile = await StartAsync(host.CreateClient(), "?client=mobile");
        var web = await StartAsync(host.CreateClient());

        Assert.Equal(("mobile", AppCallback), (mobile.Client, mobile.ReturnUrl));
        Assert.Equal(("web", WebCallback), (web.Client, web.ReturnUrl));
        // PKCE and the provider's own redirect are the same for both clients.
        var query = HttpUtility.ParseQueryString(new Uri(mobile.AuthorizationUrl).Query);
        Assert.Equal(LoginCallback, query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
    }

    [Fact]
    public async Task A_mobile_sign_in_ends_at_the_app_address_and_its_code_buys_a_token()
    {
        using var host = Host();
        Identity(Guid.NewGuid().ToString("N"), ApiDatabaseFixture.NewEmail());
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var state = StateOf(await StartAsync(browser, "?client=mobile"));

        var back = await CallbackAsync(browser, $"code=abc&state={state}");

        Assert.Equal(AppCallback, back.GetLeftPart(UriPartial.Path));
        var fragment = HttpUtility.ParseQueryString(back.Fragment.TrimStart('#'));
        Assert.NotNull(fragment["code"]);
        Assert.Equal(state, fragment["state"]);

        var client = host.CreateClient();
        var token = (await (await client.PostAsJsonAsync("/auth/oidc/token",
            new LoginTokenRequest(fragment["code"]!, fragment["state"]!))).Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var me = await client.GetFromJsonAsync<UserResponse>("/me");

        Assert.NotNull(me);
    }

    [Fact]
    public async Task A_mobile_sign_in_that_failed_lands_on_the_app_address_too()
    {
        using var host = Host();
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var state = StateOf(await StartAsync(browser, "?client=mobile"));

        var back = await CallbackAsync(browser, $"error=access_denied&state={state}");

        Assert.Equal(AppCallback, back.GetLeftPart(UriPartial.Path));
        Assert.Contains("error=access_denied", back.Fragment);
    }

    [Fact]
    public async Task A_sign_in_started_without_a_client_still_ends_at_the_web_page()
    {
        using var host = Host();
        Identity(Guid.NewGuid().ToString("N"), ApiDatabaseFixture.NewEmail());
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var state = StateOf(await StartAsync(browser));

        var back = await CallbackAsync(browser, $"code=abc&state={state}");

        Assert.Equal(WebCallback, back.GetLeftPart(UriPartial.Path));
        Assert.Contains("code=", back.Fragment);
    }

    [Fact]
    public async Task A_web_state_and_a_mobile_never_take_each_others_address()
    {
        using var host = Host();
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var webState = StateOf(await StartAsync(browser));
        var mobileState = StateOf(await StartAsync(browser, "?client=mobile"));

        Assert.Equal(AppCallback, (await CallbackAsync(browser, $"error=access_denied&state={mobileState}")).GetLeftPart(UriPartial.Path));
        Assert.Equal(WebCallback, (await CallbackAsync(browser, $"error=access_denied&state={webState}")).GetLeftPart(UriPartial.Path));
    }

    [Fact]
    public async Task An_unknown_client_is_refused_and_starts_nothing()
    {
        using var host = Host();

        var response = await host.CreateClient().GetAsync("/auth/oidc/fake/start?client=desktop");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "login_client_unknown");
    }

    [Fact]
    public async Task A_server_with_no_app_address_answers_mobile_with_409_and_serves_web_as_usual()
    {
        using var host = Host(withAppAddress: false);
        var client = host.CreateClient();

        await OAuthTestHost.AssertProblem(await client.GetAsync("/auth/oidc/fake/start?client=mobile"),
            HttpStatusCode.Conflict, "mobile_login_url_not_configured");
        var web = await StartAsync(client);

        Assert.Equal(WebCallback, web.ReturnUrl);
    }

    [Fact]
    public async Task An_unknown_provider_is_still_a_404_for_the_app()
    {
        using var host = Host();

        await OAuthTestHost.AssertProblem(await host.CreateClient().GetAsync("/auth/oidc/nope/start?client=mobile"),
            HttpStatusCode.NotFound, "login_provider_unknown");
    }
}
