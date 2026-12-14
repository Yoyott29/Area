using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Tests;

/// <summary>GET /connections/callback: state checks, code exchange, encrypted storage, provider failures.</summary>
[Trait("Category", "Integration")]
public sealed class ConnectionCallbackTests(ApiDatabaseFixture api)
    : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private readonly OAuthTestHost _host = new(api);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task An_unknown_state_is_refused_and_the_provider_is_never_called()
    {
        var response = await _host.CallbackAsync("code=abc&state=never-issued");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "invalid_callback");
        Assert.Empty(_host.Provider.Calls);
    }

    [Fact]
    public async Task A_callback_without_state_is_refused()
    {
        var response = await _host.CallbackAsync("code=abc");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "invalid_callback");
    }

    [Fact]
    public async Task An_expired_state_is_refused_and_spent()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");
        await using var db = _host.NewDb();
        await db.OAuthStates.Where(s => s.State == state)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1)));

        var response = await _host.CallbackAsync($"code=abc&state={state}");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "invalid_callback");
        Assert.Empty(_host.Provider.Calls);
        Assert.False(await db.OAuthStates.AnyAsync(s => s.State == state));
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
    }

    [Fact]
    public async Task A_state_works_once_and_a_replay_is_refused()
    {
        var (client, _) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");

        var first = await _host.CallbackAsync($"code=abc&state={state}");
        var replay = await _host.CallbackAsync($"code=abc&state={state}");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await OAuthTestHost.AssertProblem(replay, HttpStatusCode.BadRequest, "invalid_callback");
        Assert.Single(_host.Provider.TokenCalls);
    }

    [Fact]
    public async Task A_good_callback_stores_the_account_with_encrypted_tokens()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");
        await using var db = _host.NewDb();
        var verifier = (await db.OAuthStates.SingleAsync(s => s.State == state)).CodeVerifier;

        var response = await _host.CallbackAsync($"code=the-code&state={state}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("at-1", body);
        Assert.DoesNotContain("rt-1", body);
        var answer = JsonNode.Parse(body)!;
        Assert.Equal("fake", (string?)answer["serviceId"]);
        Assert.Equal("octo@example.com", (string?)answer["externalAccount"]);

        // What the app sent: the code, the stored verifier, the redirect URI and the secret, in the body.
        var exchange = Assert.Single(_host.Provider.TokenCalls);
        Assert.Equal("authorization_code", exchange.Form["grant_type"]);
        Assert.Equal("the-code", exchange.Form["code"]);
        Assert.Equal(verifier, exchange.Form["code_verifier"]);
        Assert.Equal(FakeOAuthServer.RedirectUri, exchange.Form["redirect_uri"]);
        Assert.Equal("secret-xyz", exchange.Form["client_secret"]);
        Assert.Equal("Bearer at-1", Assert.Single(_host.Provider.Calls, c => c.Path == "/userinfo").Authorization);

        // The row: consistent metadata, and ciphertext in the columns as PostgreSQL stores them.
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("fake", row.ServiceId);
        Assert.Equal("octo@example.com", row.ExternalAccount);
        Assert.Equal("read write", row.Scopes);
        Assert.Equal("active", row.Status);
        var now = DateTimeOffset.UtcNow;
        Assert.InRange(row.ExpiresAt!.Value, now.AddSeconds(3500), now.AddSeconds(3700));
        var (access, refresh, keyVersion) = await _host.RawTokensAsync(userId, "fake");
        foreach (var stored in new[] { access, refresh! })
        {
            var asText = Encoding.Latin1.GetString(stored);
            Assert.DoesNotContain("at-1", asText);
            Assert.DoesNotContain("rt-1", asText);
        }
        Assert.Equal(1, keyVersion);
        Assert.Equal("at-1", _host.Protector.ReadAccessToken(row));
        Assert.Equal("rt-1", _host.Protector.ReadRefreshToken(row));
        Assert.False(await db.OAuthStates.AnyAsync(s => s.State == state));
    }

    [Fact]
    public async Task Without_a_userinfo_endpoint_the_account_is_default_and_a_reconnect_updates_it()
    {
        var (client, userId) = await _host.LoggedInAsync();
        await CompleteAsync(client, "plain");
        _host.Provider.OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { access_token = "at-2", expires_in = 60 }));

        await CompleteAsync(client, "plain");

        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("default", row.ExternalAccount);
        Assert.Equal("at-2", _host.Protector.ReadAccessToken(row));
        // The second answer carried no refresh token: the first one is kept.
        Assert.Equal("rt-1", _host.Protector.ReadRefreshToken(row));
        Assert.DoesNotContain(_host.Provider.Calls, c => c.Path == "/userinfo");
    }

    [Theory]
    [InlineData("error=access_denied", HttpStatusCode.Forbidden, "access_denied")]
    [InlineData("error=server_error&error_description=<script>", HttpStatusCode.BadGateway, "provider_rejected")]
    [InlineData("code=", HttpStatusCode.BadRequest, "invalid_callback")]
    public async Task A_denied_or_empty_callback_stores_nothing_and_spends_the_state(
        string query, HttpStatusCode status, string code)
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");

        var response = await _host.CallbackAsync($"{query}&state={state}");

        await OAuthTestHost.AssertProblem(response, status, code);
        await _host.AssertNothingStoredAsync(userId, state);
        Assert.Empty(_host.Provider.Calls);
    }

    private async Task CompleteAsync(HttpClient client, string serviceId)
    {
        var (state, _) = await OAuthTestHost.StartAsync(client, serviceId);
        (await _host.CallbackAsync($"code=c&state={state}")).EnsureSuccessStatusCode();
    }
}
