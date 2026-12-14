using System.Net;
using Area.Api.Auth;
using Area.Infrastructure.OAuth;
using Microsoft.Extensions.Configuration;

namespace Area.Api.Tests;

/// <summary>Sign-in configuration, the userinfo reading and the one-time codes: no database, no network.</summary>
public sealed class LoginProvidersTests
{
    private static LoginProviders From(params (string Key, string Value)[] settings) =>
        LoginProviders.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => KeyValuePair.Create(s.Key, (string?)s.Value)))
            .Build());

    [Fact]
    public void A_provider_without_client_id_stays_off_even_with_its_redirect_prefilled()
    {
        var providers = From(("Area:Login:google:RedirectUri", "http://localhost:8080/auth/oidc/callback"));

        Assert.Empty(providers.Ids);
        Assert.Null(providers.WebCallbackUrl);
    }

    [Fact]
    public void Google_signs_in_with_openid_email_profile_and_no_gmail_scope()
    {
        var google = From(
                ("Area:Login:google:ClientId", "id"),
                ("Area:Login:google:ClientSecret", "secret"),
                ("Area:Login:google:RedirectUri", "http://localhost:8080/auth/oidc/callback"),
                ("Area:Web:LoginCallbackUrl", "http://localhost:8081/login/callback"))
            .ById("google")!;

        Assert.Equal("openid email profile", google.Scopes);
        Assert.Equal("https://openidconnect.googleapis.com/v1/userinfo", google.UserInfoEndpoint);
        Assert.Equal("select_account", google.AuthorizationParameters["prompt"]);
        Assert.False(google.AuthorizationParameters.ContainsKey("access_type"));
    }

    [Fact]
    public void A_provider_needs_the_web_page_to_come_back_to()
    {
        var error = Assert.Throws<InvalidOperationException>(() => From(
            ("Area:Login:google:ClientId", "id"),
            ("Area:Login:google:ClientSecret", "secret"),
            ("Area:Login:google:RedirectUri", "http://localhost:8080/auth/oidc/callback")));

        Assert.Contains(LoginProviders.WebCallbackKey, error.Message);
    }

    [Fact]
    public void A_provider_needs_a_userinfo_endpoint()
    {
        var error = Assert.Throws<InvalidOperationException>(() => From(
            ("Area:Login:other:ClientId", "id"),
            ("Area:Login:other:ClientSecret", "secret"),
            ("Area:Login:other:RedirectUri", "http://localhost:8080/auth/oidc/callback"),
            ("Area:Login:other:AuthorizationEndpoint", "https://other.test/authorize"),
            ("Area:Login:other:TokenEndpoint", "https://other.test/token"),
            ("Area:Web:LoginCallbackUrl", "http://localhost:8081/login/callback")));

        Assert.Contains("UserInfoEndpoint", error.Message);
    }

    [Theory]
    [InlineData("{\"sub\":\"1\",\"email\":\"a@b.c\",\"email_verified\":true}", true)]
    [InlineData("{\"sub\":\"1\",\"email\":\"a@b.c\",\"email_verified\":\"true\"}", true)]
    [InlineData("{\"sub\":\"1\",\"email\":\"a@b.c\",\"email_verified\":false}", false)]
    [InlineData("{\"sub\":\"1\",\"email\":\"a@b.c\"}", false)]
    public async Task The_identity_reads_sub_email_and_whether_the_email_is_verified(string userInfo, bool verified)
    {
        var fake = new FakeOAuthServer
        {
            OnUserInfo = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(userInfo, System.Text.Encoding.UTF8, "application/json"),
            }),
        };

        var identity = await fake.Client().GetIdentityAsync(FakeOAuthServer.Provider(), "at", CancellationToken.None);

        Assert.Equal(new LoginIdentity("1", "a@b.c", verified), identity);
    }

    [Fact]
    public async Task An_identity_without_sub_is_refused()
    {
        var fake = new FakeOAuthServer
        {
            OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK, new { email = "a@b.c" })),
        };

        var error = await Assert.ThrowsAsync<OAuthRejectedException>(
            () => fake.Client().GetIdentityAsync(FakeOAuthServer.Provider(), "at", CancellationToken.None));
        Assert.Equal("no_subject", error.ProviderError);
    }

    [Fact]
    public void A_one_time_code_expires_after_a_minute()
    {
        var clock = new TestClock(DateTimeOffset.UnixEpoch);
        var handoffs = new LoginHandoffs(clock);
        var user = Guid.NewGuid();

        var code = handoffs.Issue(user, "state-1");
        clock.Advance(LoginHandoffs.Lifetime);

        Assert.False(handoffs.TryTake(code, "state-1", out _));
    }

    [Fact]
    public void A_one_time_code_gives_its_user_once()
    {
        var handoffs = new LoginHandoffs(new TestClock(DateTimeOffset.UnixEpoch));
        var user = Guid.NewGuid();

        var code = handoffs.Issue(user, "state-1");

        Assert.True(handoffs.TryTake(code, "state-1", out var signedIn));
        Assert.Equal(user, signedIn);
        Assert.False(handoffs.TryTake(code, "state-1", out _));
        Assert.False(handoffs.TryTake(null, "state-1", out _));
    }
}
