using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using System.Web;
using Area.Api.Auth;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>Failure and recovery paths of sign-up, sign-in and connections, through the API. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class SignInFailurePathTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string Web = "http://web.test";
    private const string WebCallback = "http://localhost:8081/login/callback";

    [Fact]
    public async Task A_confirmation_link_older_than_24_hours_confirms_nothing()
    {
        var mailer = new Mailer();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        await using var host = ConfirmationHost(mailer, Web, clock);
        var client = NoRedirect(host);
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();

        clock.Advance(EmailConfirmations.Lifetime + TimeSpan.FromSeconds(1));
        var opened = await client.GetAsync(new Uri(mailer.Link!).PathAndQuery);

        Assert.Equal($"{Web}/login?confirmed=false", opened.Headers.Location!.ToString());
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task Without_a_web_address_the_confirmation_link_answers_in_plain_text()
    {
        var mailer = new Mailer();
        await using var host = ConfirmationHost(mailer, web: "");
        var client = NoRedirect(host);
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(ApiDatabaseFixture.NewEmail(), "correct-horse")))
            .EnsureSuccessStatusCode();
        var link = new Uri(mailer.Link!).PathAndQuery;

        var first = await client.GetAsync(link);
        var second = await client.GetAsync(link);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.BadRequest), (first.StatusCode, second.StatusCode));
        Assert.Equal("text/plain", first.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_mail_server_failure_keeps_the_account_and_a_resend_confirms_it()
    {
        var mailer = new Mailer { Down = true };
        await using var host = ConfirmationHost(mailer, Web);
        var client = NoRedirect(host);
        var email = ApiDatabaseFixture.NewEmail();

        var register = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        Assert.Null(mailer.Link);

        mailer.Down = false;
        (await client.PostAsJsonAsync("/auth/confirm/resend", new ResendConfirmationRequest(email))).EnsureSuccessStatusCode();
        await client.GetAsync(new Uri(mailer.Link!).PathAndQuery);

        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalid_grant", "invalid_grant")]
    [InlineData(HttpStatusCode.Unauthorized, "invalid_client", "provider_rejected")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "temporarily_unavailable", "provider_unavailable")]
    public async Task A_sign_in_the_provider_fails_comes_back_with_our_error_code_only(
        HttpStatusCode status, string providerError, string expected)
    {
        var provider = new FakeOAuthServer
        {
            OnToken = _ => Task.FromResult(FakeOAuthServer.Json(status, new { error = providerError })),
        };
        await using var host = LoginHost(provider);
        var client = NoRedirect(host);
        var state = await LoginStateAsync(client);

        var back = (await client.GetAsync($"/auth/oidc/callback?code=abc&state={state}")).Headers.Location!;

        Assert.Equal($"{WebCallback}#error={expected}", back.ToString());
    }

    [Fact]
    public async Task An_expired_sign_in_state_is_refused_without_calling_the_provider()
    {
        var provider = new FakeOAuthServer();
        await using var host = LoginHost(provider);
        var client = NoRedirect(host);
        var state = await LoginStateAsync(client);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            await db.OAuthStates.Where(s => s.State == state)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        var back = (await client.GetAsync($"/auth/oidc/callback?code=abc&state={state}")).Headers.Location!;

        Assert.Equal($"{WebCallback}#error=invalid_callback", back.ToString());
        Assert.Empty(provider.Calls);
    }

    [Fact]
    public async Task Connecting_again_brings_a_revoked_connection_back()
    {
        var oauth = new OAuthTestHost(api, host => host
            .UseSetting("Area:OAuth:github:ClientId", "github-client")
            .UseSetting("Area:OAuth:github:ClientSecret", "github-secret")
            .UseSetting("Area:OAuth:github:RedirectUri", FakeOAuthServer.RedirectUri)
            .UseSetting("Area:OAuth:github:TokenEndpoint", FakeOAuthServer.TokenUrl)
            .UseSetting("Area:OAuth:github:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl));
        await using var factory = oauth.Factory;
        oauth.Provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK, new { login = "octocat" }));
        var (client, userId) = await oauth.LoggedInAsync();
        await using var db = oauth.NewDb();
        var row = new UserService { UserId = userId, ServiceId = "github", ExternalAccount = "octocat", Status = "needs_reconnect" };
        oauth.Protector.SetTokens(row, "old-access", "old-refresh");
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
        Assert.Equal("needs_reconnect", await GitHubStatusAsync(client));

        var (state, _) = await OAuthTestHost.StartAsync(client, "github");
        (await oauth.CallbackAsync($"code=abc&state={state}")).EnsureSuccessStatusCode();

        Assert.Equal("connected", await GitHubStatusAsync(client));
        Assert.Equal(1, await db.UserServices.CountAsync(s => s.UserId == userId));
    }

    private static async Task<string> GitHubStatusAsync(HttpClient client)
    {
        var listed = await client.GetFromJsonAsync<List<ConnectionStatusResponse>>("/connections");
        return Assert.Single(listed!, s => s.ServiceId == "github").Status;
    }

    private WebApplicationFactory<Program> ConfirmationHost(Mailer mailer, string web, TimeProvider? clock = null) =>
        api.Factory.WithWebHostBuilder(host => host
            .UseSetting(AuthEndpoints.RequireConfirmationKey, "true")
            .UseSetting(AuthEndpoints.WebBaseUrlKey, web)
            .ConfigureTestServices(services =>
            {
                services.AddSingleton<IAccountMailer>(mailer);
                if (clock is not null)
                {
                    services.AddSingleton(clock);
                }
            }));

    private WebApplicationFactory<Program> LoginHost(FakeOAuthServer provider) =>
        api.Factory.WithWebHostBuilder(host => host
            .UseSetting("Area:Login:fake:ClientId", "client-123")
            .UseSetting("Area:Login:fake:ClientSecret", "secret-xyz")
            .UseSetting("Area:Login:fake:RedirectUri", "http://localhost:8080/auth/oidc/callback")
            .UseSetting("Area:Login:fake:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
            .UseSetting("Area:Login:fake:TokenEndpoint", FakeOAuthServer.TokenUrl)
            .UseSetting("Area:Login:fake:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl)
            .UseSetting("Area:Web:LoginCallbackUrl", WebCallback)
            .ConfigureTestServices(services => services.AddSingleton(provider.Client())));

    private static HttpClient NoRedirect(WebApplicationFactory<Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> LoginStateAsync(HttpClient client)
    {
        var started = await client.GetFromJsonAsync<AuthorizationStartResponse>("/auth/oidc/fake/start");
        return HttpUtility.ParseQueryString(new Uri(started!.AuthorizationUrl).Query)["state"]!;
    }

    private sealed class Mailer : IAccountMailer
    {
        public bool Down { get; set; }

        public string? Link { get; private set; }

        public Task SendConfirmationAsync(string email, string link, CancellationToken ct)
        {
            if (Down)
            {
                throw new SmtpException("The mail server is down.");
            }
            Link = link;
            return Task.CompletedTask;
        }
    }
}
