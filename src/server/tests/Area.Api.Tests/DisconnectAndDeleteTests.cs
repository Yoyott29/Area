using System.Net;
using Area.Abstractions;
using Area.Engine.Runs;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// Giving a grant back and erasing a person: DELETE /connections/{serviceId} and DELETE /me. The provider
/// is a fake with a revocation endpoint ("fake") or without one ("plain"), so both answers are real.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DisconnectAndDeleteTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private const string Access = "at-seed";
    private readonly OAuthTestHost _host = new(api);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task A_disconnect_removes_the_connection_and_revokes_the_grant_at_the_provider()
    {
        var (client, userId) = await SeedAsync("fake");

        var answer = await client.DeleteAsync("/connections/fake");

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Empty(await answer.Content.ReadAsByteArrayAsync());
        var revoke = Assert.Single(_host.Provider.RevokeCalls);
        Assert.Equal(Access, revoke.Form["token"]);
        Assert.Equal("access_token", revoke.Form["token_type_hint"]);
        Assert.Equal("client-123", revoke.Form["client_id"]);
        await using var db = _host.NewDb();
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
    }

    [Fact]
    public async Task A_second_disconnect_is_a_404_and_says_so()
    {
        var (client, _) = await SeedAsync("fake");
        (await client.DeleteAsync("/connections/fake")).EnsureSuccessStatusCode();

        var second = await client.DeleteAsync("/connections/fake");

        await OAuthTestHost.AssertProblem(second, HttpStatusCode.NotFound, "service_not_connected");
        Assert.Single(_host.Provider.RevokeCalls);
    }

    [Fact]
    public async Task A_service_that_was_never_connected_answers_404_and_nothing_is_revoked()
    {
        var (client, _) = await SeedAsync("fake");

        var answer = await client.DeleteAsync("/connections/notion");

        await OAuthTestHost.AssertProblem(answer, HttpStatusCode.NotFound, "service_not_connected");
        Assert.Empty(_host.Provider.RevokeCalls);
    }

    [Fact]
    public async Task A_disconnect_needs_a_logged_in_user()
    {
        var anonymous = _host.Factory.CreateClient();

        var answer = await anonymous.DeleteAsync("/connections/fake");

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
    }

    [Fact]
    public async Task A_provider_without_a_revocation_endpoint_loses_the_row_and_is_never_asked()
    {
        var (client, userId) = await SeedAsync("plain");

        var answer = await client.DeleteAsync("/connections/plain");

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Empty(_host.Provider.RevokeCalls);
        await using var db = _host.NewDb();
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
    }

    [Fact]
    public async Task A_provider_that_refuses_the_revocation_still_loses_the_connection()
    {
        var (client, _) = await SeedAsync("fake");
        _host.Provider.OnRevoke = _ => Task.FromResult(
            FakeOAuthServer.Json(HttpStatusCode.ServiceUnavailable, new { error = "unavailable" }));

        var answer = await client.DeleteAsync("/connections/fake");

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Single(_host.Provider.RevokeCalls);
    }

    // The card's test: a workflow that runs on the service, then the disconnect, then the next run.
    [Fact]
    public async Task An_area_that_runs_on_a_service_stops_with_a_known_error_once_it_is_disconnected()
    {
        var (client, userId) = await SeedAsync("fake");
        Assert.Equal(Access, await TokenAsync(userId));

        (await client.DeleteAsync("/connections/fake")).EnsureSuccessStatusCode();
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => TokenAsync(userId));

        Assert.Equal("not_connected", error.Code);
        Assert.Contains("fake", error.Message);
    }

    [Fact]
    public async Task Deleting_the_account_takes_its_workflows_sessions_and_tokens_with_it()
    {
        var (client, userId) = await SeedAsync("fake");
        var areaId = await SeedWorkflowAsync(userId);

        var answer = await client.DeleteAsync("/me");

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        var revoke = Assert.Single(_host.Provider.RevokeCalls);
        Assert.Equal(Access, revoke.Form["token"]);
        await using var db = _host.NewDb();
        Assert.False(await db.Users.AnyAsync(u => u.Id == userId));
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
        Assert.False(await db.UserIdentities.AnyAsync(i => i.UserId == userId));
        Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == userId));
        Assert.False(await db.EmailConfirmations.AnyAsync(c => c.UserId == userId));
        Assert.False(await db.OAuthStates.AnyAsync(s => s.UserId == userId));
        Assert.False(await db.Areas.AnyAsync(a => a.UserId == userId));
        Assert.False(await db.Runs.AnyAsync(r => r.AreaId == areaId));
        Assert.False(await db.SeenEvents.AnyAsync(e => e.AreaId == areaId));
    }

    [Fact]
    public async Task A_deleted_account_cannot_read_itself_anymore_and_a_second_delete_is_a_401()
    {
        var (client, _) = await SeedAsync("fake");
        (await client.DeleteAsync("/me")).EnsureSuccessStatusCode();

        var me = await client.GetAsync("/me");
        var again = await client.DeleteAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task An_account_only_known_to_an_openid_provider_can_be_deleted()
    {
        var (client, userId) = await SeedAsync("fake");
        await using (var db = _host.NewDb())
        {
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            user.PasswordHash = null;
            db.UserIdentities.Add(new UserIdentity { UserId = userId, Provider = "google", Subject = "42" });
            await db.SaveChangesAsync();
        }

        (await client.DeleteAsync("/me")).EnsureSuccessStatusCode();

        await using var after = _host.NewDb();
        Assert.False(await after.UserIdentities.AnyAsync(i => i.UserId == userId));
    }

    [Fact]
    public async Task A_delete_of_me_needs_a_logged_in_user()
    {
        var anonymous = _host.Factory.CreateClient();

        var answer = await anonymous.DeleteAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
    }

    /// <summary>A logged-in user with one stored connection of <paramref name="serviceId"/>, both hosts knowing
    /// the provider of that id.</summary>
    private async Task<(HttpClient Client, Guid UserId)> SeedAsync(string serviceId)
    {
        var (client, userId) = await _host.LoggedInAsync();
        await using var db = _host.NewDb();
        var row = new UserService { UserId = userId, ServiceId = serviceId, ExternalAccount = "octo@example.com" };
        _host.Protector.SetTokens(row, Access, "rt-seed");
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
        return (client, userId);
    }

    /// <summary>An AREA with one run and one seen event, to watch the cascade take them.</summary>
    private async Task<Guid> SeedWorkflowAsync(Guid userId)
    {
        await using var db = _host.NewDb();
        var area = new AreaRow
        {
            UserId = userId,
            Name = "Merge notices",
            TriggerType = "github.new_issue",
            Definition = System.Text.Json.JsonDocument.Parse("""{ "schemaVersion": 1, "trigger": {} }""").RootElement,
            TriggerState = System.Text.Json.JsonDocument.Parse("{}").RootElement,
        };
        db.Areas.Add(area);
        await db.SaveChangesAsync();
        db.Runs.Add(new Run
        {
            AreaId = area.Id,
            EventKey = "github:issue:1",
            DefinitionSnapshot = area.Definition,
            TriggerOutput = area.TriggerState,
            Status = "succeeded",
        });
        db.SeenEvents.Add(new SeenEvent { AreaId = area.Id, EventKey = "github:issue:1" });
        db.UserIdentities.Add(new UserIdentity { UserId = userId, Provider = "github", Subject = "octocat" });
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = $"hash-{Guid.NewGuid():N}",
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
        });
        db.EmailConfirmations.Add(new EmailConfirmation
        {
            TokenHash = $"mail-{Guid.NewGuid():N}",
            UserId = userId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
        });
        await db.SaveChangesAsync();
        return area.Id;
    }

    // What a node does on every run: read the stored token through the engine's accessor.
    private Task<string> TokenAsync(Guid userId) =>
        new StoredConnection(_host.Factory.Services.GetRequiredService<IServiceScopeFactory>(), userId, "fake")
            .GetAccessTokenAsync(CancellationToken.None);

}
