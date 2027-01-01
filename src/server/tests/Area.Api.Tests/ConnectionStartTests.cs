using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Area.Infrastructure.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Area.Api.Tests;

/// <summary>GET /connections/{serviceId}/start on a real PostgreSQL, against a fake provider.</summary>
[Trait("Category", "Integration")]
public sealed class ConnectionStartTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private readonly OAuthTestHost _host = new(api);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task Start_needs_a_logged_in_user()
    {
        var response = await _host.Factory.CreateClient().GetAsync("/connections/fake/start");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Start_for_a_service_without_provider_is_a_404_problem()
    {
        var (client, _) = await _host.LoggedInAsync();

        var response = await client.GetAsync("/connections/nobody/start");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("service_not_connectable", (string?)problem["code"]);
    }

    [Fact]
    public async Task Start_builds_the_provider_url_with_a_pkce_s256_challenge()
    {
        var (client, userId) = await _host.LoggedInAsync();

        var (state, url) = await OAuthTestHost.StartAsync(client, "fake");

        var query = HttpUtility.ParseQueryString(url.Query);
        Assert.Equal(FakeOAuthServer.AuthorizeUrl, url.GetLeftPart(UriPartial.Path));
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("client-123", query["client_id"]);
        Assert.Equal(FakeOAuthServer.RedirectUri, query["redirect_uri"]);
        Assert.Equal("read write", query["scope"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.DoesNotContain("secret-xyz", url.ToString());

        // The state is stored, bound to the user, and the challenge is the S256 of the stored verifier.
        await using var db = _host.NewDb();
        var saved = await db.OAuthStates.SingleAsync(s => s.State == state);
        Assert.Equal(userId, saved.UserId);
        Assert.Equal("fake", saved.ServiceId);
        Assert.Equal(FakeOAuthServer.RedirectUri, saved.RedirectUri);
        Assert.Equal(43, saved.CodeVerifier.Length);
        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(saved.CodeVerifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, query["code_challenge"]);
        Assert.NotEqual(saved.CodeVerifier, state);
        Assert.InRange(saved.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(10.5));
    }

    [Fact]
    public async Task Two_starts_never_share_a_state_or_a_verifier()
    {
        var (client, _) = await _host.LoggedInAsync();

        var (first, _) = await OAuthTestHost.StartAsync(client, "fake");
        var (second, _) = await OAuthTestHost.StartAsync(client, "fake");

        await using var db = _host.NewDb();
        var rows = await db.OAuthStates.Where(s => s.State == first || s.State == second).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.NotEqual(first, second);
        Assert.NotEqual(rows[0].CodeVerifier, rows[1].CodeVerifier);
    }

    [Fact]
    public async Task A_new_start_sweeps_the_states_that_expired()
    {
        var (client, _) = await _host.LoggedInAsync();
        var (stale, _) = await OAuthTestHost.StartAsync(client, "fake");
        await using var db = _host.NewDb();
        await db.OAuthStates.Where(s => s.State == stale)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));

        await OAuthTestHost.StartAsync(client, "fake");

        Assert.False(await db.OAuthStates.AnyAsync(s => s.State == stale));
    }

    [Fact]
    public void Google_is_known_without_any_url_in_the_configuration()
    {
        var providers = OAuthProviders.FromConfiguration(Config(new()
        {
            ["Area:OAuth:google:ClientId"] = "id",
            ["Area:OAuth:google:ClientSecret"] = "secret",
            ["Area:OAuth:google:RedirectUri"] = "http://localhost:8080/connections/callback",
        }));

        var google = Assert.IsType<OAuthProvider>(providers.ForService("gmail"));
        Assert.Equal("https://accounts.google.com/o/oauth2/v2/auth", google.AuthorizationEndpoint);
        Assert.Equal("https://oauth2.googleapis.com/token", google.TokenEndpoint);
        Assert.Equal("https://oauth2.googleapis.com/revoke", google.RevocationEndpoint);
        Assert.Equal("offline", google.AuthorizationParameters["access_type"]);
        Assert.Contains("https://www.googleapis.com/auth/gmail.readonly", google.Scopes);
    }

    [Fact]
    public void GitHub_is_known_without_any_url_in_the_configuration()
    {
        var providers = OAuthProviders.FromConfiguration(Config(new()
        {
            ["Area:OAuth:github:ClientId"] = "id",
            ["Area:OAuth:github:ClientSecret"] = "secret",
            ["Area:OAuth:github:RedirectUri"] = "http://localhost:8080/connections/callback",
        }));

        var github = Assert.IsType<OAuthProvider>(providers.ForService("github"));
        Assert.Equal("https://github.com/login/oauth/authorize", github.AuthorizationEndpoint);
        Assert.Equal("https://github.com/login/oauth/access_token", github.TokenEndpoint);
        Assert.Equal("https://api.github.com/user", github.UserInfoEndpoint);
        Assert.Equal("public_repo", github.Scopes);
        // An OAuth App cannot revoke a grant, so disconnecting a GitHub account only removes it here.
        Assert.Null(github.RevocationEndpoint);
        Assert.Null(providers.ForService("gmail"));
    }

    [Fact]
    public void A_provider_with_no_credentials_stays_off_and_a_half_filled_one_stops_the_start()
    {
        var off = OAuthProviders.FromConfiguration(Config(new()
        {
            ["Area:OAuth:google:ClientId"] = "",
            ["Area:OAuth:google:ClientSecret"] = "",
            ["Area:OAuth:google:RedirectUri"] = "",
        }));
        Assert.Empty(off.All);

        Assert.Throws<InvalidOperationException>(() => OAuthProviders.FromConfiguration(Config(new()
        {
            ["Area:OAuth:google:ClientId"] = "id",
        })));
    }

    [Fact]
    public void Two_providers_serving_one_service_stop_the_start_and_name_themselves()
    {
        var error = Assert.Throws<InvalidOperationException>(() => OAuthProviders.FromConfiguration(Config(new()
        {
            ["Area:OAuth:google:ClientId"] = "id",
            ["Area:OAuth:google:ClientSecret"] = "secret",
            ["Area:OAuth:google:RedirectUri"] = "http://localhost:8080/connections/callback",
            ["Area:OAuth:other:ServiceId"] = "gmail",
            ["Area:OAuth:other:ClientId"] = "id",
            ["Area:OAuth:other:ClientSecret"] = "secret",
            ["Area:OAuth:other:RedirectUri"] = "http://localhost:8080/connections/callback",
            ["Area:OAuth:other:AuthorizationEndpoint"] = "https://other.test/authorize",
            ["Area:OAuth:other:TokenEndpoint"] = "https://other.test/token",
        })));

        Assert.Contains("google", error.Message);
        Assert.Contains("other", error.Message);
        Assert.Contains("gmail", error.Message);
        Assert.DoesNotContain("same key", error.Message);
    }

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
