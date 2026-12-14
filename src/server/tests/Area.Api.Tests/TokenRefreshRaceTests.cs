using System.Net;
using Area.Infrastructure.OAuth;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Tests;

/// <summary>
/// Two refreshes of the same connection at once. The rule under test: a write is a compare-and-swap on
/// the access-token blob that was read, and the loser returns what the winner stored.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TokenRefreshRaceTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly OAuthTestHost _host = new(api);
    private readonly TestClock _clock = new(Start);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task Two_refreshes_at_once_leave_one_row_with_the_token_both_callers_got()
    {
        var userId = await _host.SeedAsync(Start, TimeSpan.Zero);
        var bothArrived = new TaskCompletionSource();
        var arrivals = 0;
        // Each caller is held at the provider until the other one is there too, so both read the
        // old row before either writes; they get different tokens, which makes a lost write visible.
        _host.Provider.OnToken = async _ =>
        {
            var number = Interlocked.Increment(ref arrivals);
            if (number == 2)
            {
                bothArrived.SetResult();
            }
            await bothArrived.Task;
            return FakeOAuthServer.Json(HttpStatusCode.OK, new { access_token = $"token-{number}", expires_in = 900 });
        };

        var results = await Task.WhenAll(
            _host.Tokens(_clock).GetValidAccessTokenAsync(userId, "fake"),
            _host.Tokens(_clock).GetValidAccessTokenAsync(userId, "fake"));

        Assert.Equal(2, _host.Provider.TokenCalls.Count);
        Assert.Equal(results[0], results[1]);
        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal(results[0], _host.Protector.ReadAccessToken(row));
        Assert.StartsWith("token-", results[0]);
        Assert.Equal("active", row.Status);
        Assert.Equal(Start.AddSeconds(900), row.ExpiresAt);
    }

    [Fact]
    public async Task A_loser_that_gets_invalid_grant_does_not_flag_a_row_the_winner_just_refreshed()
    {
        var userId = await _host.SeedAsync(Start, TimeSpan.Zero);
        var bothArrived = new TaskCompletionSource();
        var winnerDone = new TaskCompletionSource();
        var arrivals = 0;
        // A provider that rotates refresh tokens: the first call wins, the second one presents a
        // refresh token that is already spent. It is answered only after the winner has written.
        _host.Provider.OnToken = async _ =>
        {
            var number = Interlocked.Increment(ref arrivals);
            if (number == 2)
            {
                bothArrived.SetResult();
            }
            await bothArrived.Task;
            if (number == 1)
            {
                return FakeOAuthServer.Json(HttpStatusCode.OK,
                    new { access_token = "winner", refresh_token = "rotated", expires_in = 900 });
            }
            await winnerDone.Task;
            return FakeOAuthServer.Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
        };

        var first = _host.Tokens(_clock).GetValidAccessTokenAsync(userId, "fake");
        var second = _host.Tokens(_clock).GetValidAccessTokenAsync(userId, "fake");
        // Only the first caller can finish: the other one is parked until winnerDone is set.
        var winnerTask = await Task.WhenAny(first, second);
        var winner = await winnerTask;
        winnerDone.SetResult();
        var loser = await (winnerTask == first ? second : first);

        Assert.Equal("winner", winner);
        Assert.Equal("winner", loser);
        await using var db = _host.NewDb();
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal("active", row.Status);
        Assert.Equal("rotated", _host.Protector.ReadRefreshToken(row));
    }
}
