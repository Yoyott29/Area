using System.Net;
using System.Text;
using Area.Infrastructure.OAuth;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Tests;

/// <summary>GetValidAccessToken against a real PostgreSQL: refresh margin, invalid_grant, transient errors.</summary>
[Trait("Category", "Integration")]
public sealed class TokenRefreshTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly OAuthTestHost _host = new(api);
    private readonly TestClock _clock = new(Start);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task A_token_that_is_still_good_is_returned_without_calling_the_provider()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.FromSeconds(61));

        var token = await Tokens().GetValidAccessTokenAsync(userId, "fake");

        Assert.Equal("old-access", token);
        Assert.Empty(_host.Provider.Calls);
    }

    [Fact]
    public async Task A_token_without_expiry_is_never_refreshed()
    {
        var userId = await SeedAsync(expiresIn: null);

        Assert.Equal("old-access", await Tokens().GetValidAccessTokenAsync(userId, "fake"));
        Assert.Empty(_host.Provider.Calls);
    }

    [Fact]
    public async Task A_token_inside_the_margin_is_refreshed_and_the_row_updated()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.FromSeconds(59));
        _host.Provider.OnToken = _ => Reply(new { access_token = "new-access", expires_in = 1800, scope = "read" });

        var token = await Tokens().GetValidAccessTokenAsync(userId, "fake");

        Assert.Equal("new-access", token);
        var call = Assert.Single(_host.Provider.TokenCalls);
        Assert.Equal("refresh_token", call.Form["grant_type"]);
        Assert.Equal("old-refresh", call.Form["refresh_token"]);
        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("new-access", _host.Protector.ReadAccessToken(row));
        // The provider did not rotate the refresh token: the old one stays.
        Assert.Equal("old-refresh", _host.Protector.ReadRefreshToken(row));
        Assert.Equal(Start.AddSeconds(1800), row.ExpiresAt);
        Assert.Equal("read", row.Scopes);
        Assert.Equal("active", row.Status);
        var (access, refresh, _) = await _host.RawTokensAsync(userId, "fake");
        Assert.DoesNotContain("new-access", Encoding.Latin1.GetString(access));
        Assert.DoesNotContain("old-refresh", Encoding.Latin1.GetString(refresh!));
    }

    [Fact]
    public async Task A_rotated_refresh_token_replaces_the_old_one()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.Zero);
        _host.Provider.OnToken = _ => Reply(new { access_token = "a2", refresh_token = "r2", expires_in = 60 });

        await Tokens().GetValidAccessTokenAsync(userId, "fake");

        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("r2", _host.Protector.ReadRefreshToken(row));
    }

    [Fact]
    public async Task Invalid_grant_flags_the_row_and_nobody_asks_the_provider_again()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.Zero);
        _host.Provider.OnToken = _ => Reply(new { error = "invalid_grant" }, HttpStatusCode.BadRequest);

        await Assert.ThrowsAsync<ReconnectRequiredException>(() => Tokens().GetValidAccessTokenAsync(userId, "fake"));
        await Assert.ThrowsAsync<ReconnectRequiredException>(() => Tokens().GetValidAccessTokenAsync(userId, "fake"));

        Assert.Single(_host.Provider.TokenCalls);
        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("needs_reconnect", row.Status);
        Assert.Equal("old-access", _host.Protector.ReadAccessToken(row));
    }

    [Fact]
    public async Task An_expired_token_with_no_refresh_token_needs_a_reconnect_without_any_call()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.Zero, refreshToken: null);

        await Assert.ThrowsAsync<ReconnectRequiredException>(() => Tokens().GetValidAccessTokenAsync(userId, "fake"));

        Assert.Empty(_host.Provider.Calls);
        await using var db = _host.NewDb();
        Assert.Equal("needs_reconnect", (await db.UserServices.SingleAsync(s => s.UserId == userId)).Status);
    }

    [Theory]
    [InlineData(503)]
    [InlineData(500)]
    [InlineData(429)]
    public async Task A_failing_provider_is_transient_and_leaves_the_row_alone(int providerStatus)
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.Zero);
        _host.Provider.OnToken = _ => Reply(new { error = "temporarily_unavailable" }, (HttpStatusCode)providerStatus);

        await Assert.ThrowsAsync<OAuthTransientException>(() => Tokens().GetValidAccessTokenAsync(userId, "fake"));

        // Still active, so the next call tries again, and succeeds once the provider is back.
        _host.Provider.OnToken = _ => Reply(new { access_token = "back", expires_in = 60 });
        Assert.Equal("back", await Tokens().GetValidAccessTokenAsync(userId, "fake"));
        Assert.Equal(2, _host.Provider.TokenCalls.Count);
        await using var db = _host.NewDb();
        Assert.Equal("active", (await db.UserServices.SingleAsync(s => s.UserId == userId)).Status);
    }

    [Fact]
    public async Task An_unreachable_provider_is_transient_too()
    {
        var userId = await SeedAsync(expiresIn: TimeSpan.Zero);
        _host.Provider.OnToken = _ => throw new HttpRequestException("no route to host");

        await Assert.ThrowsAsync<OAuthTransientException>(() => Tokens().GetValidAccessTokenAsync(userId, "fake"));
    }

    [Fact]
    public async Task No_connection_is_reported_as_missing()
    {
        await Assert.ThrowsAsync<ConnectionMissingException>(
            () => Tokens().GetValidAccessTokenAsync(Guid.NewGuid(), "fake"));
    }

    private ConnectionTokens Tokens() => _host.Tokens(_clock);

    private Task<Guid> SeedAsync(TimeSpan? expiresIn, string? refreshToken = "old-refresh") =>
        _host.SeedAsync(Start, expiresIn, refreshToken);

    private static Task<HttpResponseMessage> Reply(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        Task.FromResult(FakeOAuthServer.Json(status, body));
}
