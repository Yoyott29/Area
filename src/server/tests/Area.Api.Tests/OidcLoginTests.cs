using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// Signing in with an identity provider (/auth/oidc/*), against a fake provider: the test plays the browser,
/// the provider answers token and userinfo. The account rules are the point: who gets created, who gets
/// linked, and what is refused.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OidcLoginTests : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private const string LoginCallback = "http://localhost:8080/auth/oidc/callback";
    private const string WebCallback = "http://localhost:8081/login/callback";

    private readonly FakeOAuthServer _provider = new();
    private readonly WebApplicationFactory<Program> _factory;

    public OidcLoginTests(ApiDatabaseFixture api)
    {
        _factory = api.Factory.WithWebHostBuilder(host =>
        {
            host.UseSetting("Area:Login:fake:ClientId", "client-123")
                .UseSetting("Area:Login:fake:ClientSecret", "secret-xyz")
                .UseSetting("Area:Login:fake:RedirectUri", LoginCallback)
                .UseSetting("Area:Login:fake:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
                .UseSetting("Area:Login:fake:TokenEndpoint", FakeOAuthServer.TokenUrl)
                .UseSetting("Area:Login:fake:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl)
                .UseSetting("Area:Login:fake:Scopes", "openid email")
                .UseSetting("Area:Web:LoginCallbackUrl", WebCallback)
                // A service provider on the same fake, to check the two flows never take each other's state.
                .UseSetting("Area:OAuth:fake:ClientId", "client-123")
                .UseSetting("Area:OAuth:fake:ClientSecret", "secret-xyz")
                .UseSetting("Area:OAuth:fake:RedirectUri", FakeOAuthServer.RedirectUri)
                .UseSetting("Area:OAuth:fake:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
                .UseSetting("Area:OAuth:fake:TokenEndpoint", FakeOAuthServer.TokenUrl);
            host.ConfigureTestServices(services => services.AddSingleton(_provider.Client()));
        });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task The_login_page_learns_which_providers_are_on()
    {
        var body = await _factory.CreateClient().GetFromJsonAsync<LoginProvidersResponse>("/auth/oidc/providers");

        Assert.Equal(["fake"], body!.Providers);
    }

    [Fact]
    public async Task Start_asks_for_openid_with_pkce_and_comes_back_to_the_login_callback()
    {
        var (_, url) = await StartAsync();
        var query = HttpUtility.ParseQueryString(url.Query);

        Assert.Equal(FakeOAuthServer.AuthorizeUrl, url.GetLeftPart(UriPartial.Path));
        Assert.Equal("openid email", query["scope"]);
        Assert.Equal(LoginCallback, query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(43, query["code_challenge"]!.Length);
    }

    [Fact]
    public async Task An_unknown_provider_cannot_be_started()
    {
        var response = await _factory.CreateClient().GetAsync("/auth/oidc/nope/start");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.NotFound, "login_provider_unknown");
    }

    [Fact]
    public async Task A_first_sign_in_creates_a_passwordless_account_linked_to_the_identity()
    {
        var email = ApiDatabaseFixture.NewEmail();
        var subject = Guid.NewGuid().ToString("N");
        Identity(subject, email, verified: true);

        var me = await SignedInAsync();

        Assert.Equal(email, me.Email);
        await using var db = NewDb();
        var user = await db.Users.SingleAsync(u => u.Id == me.Id);
        Assert.Null(user.PasswordHash);
        Assert.NotNull(user.EmailConfirmedAt);
        var link = await db.UserIdentities.SingleAsync(i => i.UserId == me.Id);
        Assert.Equal(("fake", subject), (link.Provider, link.Subject));
    }

    [Fact]
    public async Task The_same_identity_signs_in_the_same_user_every_time()
    {
        var subject = Guid.NewGuid().ToString("N");
        Identity(subject, ApiDatabaseFixture.NewEmail(), verified: true);

        var first = await SignedInAsync();
        var second = await SignedInAsync();

        Assert.Equal(first.Id, second.Id);
        await using var db = NewDb();
        Assert.Equal(1, await db.UserIdentities.CountAsync(i => i.Subject == subject));
    }

    [Fact]
    public async Task A_verified_email_joins_the_password_account_that_already_has_it()
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = _factory.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        Identity(Guid.NewGuid().ToString("N"), email.ToUpperInvariant(), verified: true);

        var me = await SignedInAsync();

        await using var db = NewDb();
        Assert.Equal(me.Id, (await db.Users.SingleAsync(u => u.Email == email)).Id);
        // The password still works: linking adds a way in, it does not replace one.
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task An_unverified_email_never_takes_over_an_existing_account()
    {
        var email = ApiDatabaseFixture.NewEmail();
        (await _factory.CreateClient().PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse")))
            .EnsureSuccessStatusCode();
        var subject = Guid.NewGuid().ToString("N");
        Identity(subject, email, verified: false);

        var (state, _) = await StartAsync();
        var back = await CallbackAsync($"code=abc&state={state}");

        Assert.Equal("account_exists", Fragment(back)["error"]);
        await using var db = NewDb();
        Assert.False(await db.UserIdentities.AnyAsync(i => i.Subject == subject));
    }

    [Fact]
    public async Task A_provider_that_gives_no_email_is_refused()
    {
        _provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK, new { sub = "no-mail" }));

        var (state, _) = await StartAsync();
        var back = await CallbackAsync($"code=abc&state={state}");

        Assert.Equal("no_email", Fragment(back)["error"]);
    }

    [Fact]
    public async Task The_one_time_code_works_once_and_only_with_its_state()
    {
        Identity(Guid.NewGuid().ToString("N"), ApiDatabaseFixture.NewEmail(), verified: true);
        var client = _factory.CreateClient();

        var (state, _) = await StartAsync();
        var back = Fragment(await CallbackAsync($"code=abc&state={state}"));
        Assert.Equal(state, back["state"]);
        // A wrong state spends the code: the right one cannot be tried after it.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/auth/oidc/token", new LoginTokenRequest(back["code"]!, "other"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/auth/oidc/token", new LoginTokenRequest(back["code"]!, state))).StatusCode);

        var (again, _) = await StartAsync();
        var next = Fragment(await CallbackAsync($"code=abc&state={again}"));
        var request = new LoginTokenRequest(next["code"]!, again);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/auth/oidc/token", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/auth/oidc/token", request)).StatusCode);
    }

    [Fact]
    public async Task A_refused_consent_comes_back_as_an_error_and_the_provider_is_not_called()
    {
        var (state, _) = await StartAsync();

        var back = await CallbackAsync($"error=access_denied&state={state}");

        Assert.Equal(WebCallback, back.GetLeftPart(UriPartial.Path));
        Assert.Equal("access_denied", Fragment(back)["error"]);
        Assert.Empty(_provider.TokenCalls);
    }

    [Fact]
    public async Task A_replayed_state_is_refused()
    {
        Identity(Guid.NewGuid().ToString("N"), ApiDatabaseFixture.NewEmail(), verified: true);
        var (state, _) = await StartAsync();

        Assert.NotNull(Fragment(await CallbackAsync($"code=abc&state={state}"))["code"]);
        Assert.Equal("invalid_callback", Fragment(await CallbackAsync($"code=abc&state={state}"))["error"]);
    }

    [Fact]
    public async Task A_connection_state_is_no_login_and_a_login_state_is_no_connection()
    {
        // A logged-in user's "connect a service" state, brought to the login callback.
        var client = _factory.CreateClient();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var token = (await (await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse")))
            .Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var (connectionState, _) = await OAuthTestHost.StartAsync(client, "fake");
        Assert.Equal("invalid_callback", Fragment(await CallbackAsync($"code=abc&state={connectionState}"))["error"]);

        // A login state, brought to the connection callback.
        var (loginState, _) = await StartAsync();
        var response = await _factory.CreateClient().GetAsync($"/connections/callback?code=abc&state={loginState}");
        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "invalid_callback");
        Assert.Empty(_provider.TokenCalls);
    }

    private void Identity(string subject, string email, bool verified) =>
        _provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { sub = subject, email, email_verified = verified }));

    private async Task<(string State, Uri Url)> StartAsync()
    {
        var started = await _factory.CreateClient().GetFromJsonAsync<AuthorizationStartResponse>("/auth/oidc/fake/start");
        var url = new Uri(started!.AuthorizationUrl);
        return (HttpUtility.ParseQueryString(url.Query)["state"]!, url);
    }

    // The provider's redirect, followed by a browser: always a 302 to the web client.
    private async Task<Uri> CallbackAsync(string query)
    {
        var browser = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await browser.GetAsync($"/auth/oidc/callback?{query}");
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        return response.Headers.Location!;
    }

    // The whole sign-in as the web client walks it, then /me with the token it got.
    private async Task<UserResponse> SignedInAsync()
    {
        var (state, _) = await StartAsync();
        var back = await CallbackAsync($"code=abc&state={state}");
        Assert.Equal(WebCallback, back.GetLeftPart(UriPartial.Path));
        Assert.Empty(back.Query);
        var fragment = Fragment(back);

        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/auth/oidc/token", new LoginTokenRequest(fragment["code"]!, fragment["state"]!));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return (await client.GetFromJsonAsync<UserResponse>("/me"))!;
    }

    private static System.Collections.Specialized.NameValueCollection Fragment(Uri uri) =>
        HttpUtility.ParseQueryString(uri.Fragment.TrimStart('#'));

    private AreaDb NewDb() => new(new DbContextOptionsBuilder<AreaDb>()
        .UseNpgsql(_factory.Services.GetRequiredService<AreaDataOptions>().ConnectionString).Options);
}
