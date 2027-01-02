using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Endpoints;
using Area.Engine.Runs;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// PUT /connections/{serviceId} and what GET and DELETE make of a stored key. No connector of the catalogue
/// takes a key yet, so the host registers one that does ("vault"); "fake" is an OAuth2 service beside it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ConnectionKeyTests : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private const string Key = "sk-live-0123456789";
    private const string OtherKey = "sk-live-9876543210";
    private readonly OAuthTestHost _host;

    public ConnectionKeyTests(ApiDatabaseFixture api) =>
        _host = new OAuthTestHost(api, host => host.ConfigureTestServices(services => services
            .AddService(new ServiceInfo("vault", "Vault", AuthKind.None))
            .AddApiKeyService("vault")
            .AddService(new ServiceInfo("fake", "Fake", AuthKind.OAuth2))
            // Declared by mistake on an OAuth2 service: the sign-in stays the only way in.
            .AddApiKeyService("fake")));

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Fact]
    public async Task A_stored_key_is_listed_as_a_key_and_never_comes_back()
    {
        var (client, _) = await _host.LoggedInAsync();
        var before = await StatusAsync(client, "vault");

        var stored = await PutAsync(client, "vault", Key);
        var listing = await client.GetAsync("/connections");

        Assert.Equal(new ConnectionStatusResponse("vault", false, "not_connected", null, "none"), before);
        Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);
        Assert.Empty(await stored.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
        var body = await listing.Content.ReadAsStringAsync();
        Assert.Contains("\"api_key\"", body);
        Assert.DoesNotContain(Key, body);
        // Nor the marker that tells a key row from an account.
        Assert.DoesNotContain(ApiKeyConnections.Account, body);
        Assert.Equal(new ConnectionStatusResponse("vault", false, "connected", null, "api_key"),
            await StatusAsync(client, "vault"));
    }

    [Fact]
    public async Task A_key_is_encrypted_at_rest_and_is_what_the_nodes_of_the_service_get()
    {
        var (client, userId) = await _host.LoggedInAsync();

        // The spaces a paste brings along are not part of the key.
        (await PutAsync(client, "vault", $"  {Key}\n")).EnsureSuccessStatusCode();

        var (access, refresh, version) = await _host.RawTokensAsync(userId, "vault");
        Assert.DoesNotContain(Key, Encoding.Latin1.GetString(access));
        Assert.Equal(Key, _host.Protector.Decrypt(access));
        Assert.Null(refresh);
        Assert.Equal(_host.Protector.CurrentVersion, version);
        Assert.Equal(Key, await NodeTokenAsync(userId));
    }

    [Fact]
    public async Task Storing_twice_replaces_the_key_in_the_same_row()
    {
        var (client, userId) = await _host.LoggedInAsync();
        (await PutAsync(client, "vault", Key)).EnsureSuccessStatusCode();
        var first = await RowAsync(userId);

        var again = await PutAsync(client, "vault", OtherKey);

        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(first.Id, (await RowAsync(userId)).Id);
        Assert.Equal(OtherKey, await NodeTokenAsync(userId));
    }

    [Fact]
    public async Task Keys_stored_at_the_same_time_leave_one_row()
    {
        var (client, userId) = await _host.LoggedInAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => PutAsync(client, "vault", $"key-{i}")));

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.NoContent, a.StatusCode));
        Assert.StartsWith("key-", _host.Protector.ReadAccessToken(await RowAsync(userId)));
    }

    [Fact]
    public async Task Delete_removes_a_stored_key_and_the_listing_agrees()
    {
        var (client, _) = await _host.LoggedInAsync();
        (await PutAsync(client, "vault", Key)).EnsureSuccessStatusCode();

        var deleted = await client.DeleteAsync("/connections/vault");
        var again = await client.DeleteAsync("/connections/vault");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await OAuthTestHost.AssertProblem(again, HttpStatusCode.NotFound, "service_not_connected");
        var listed = await StatusAsync(client, "vault");
        Assert.Equal(("not_connected", "none"), (listed.Status, listed.Credential));
        Assert.Empty(_host.Provider.RevokeCalls);
    }

    [Fact]
    public async Task An_outside_sign_in_keeps_its_login_and_its_credential_beside_a_stored_key()
    {
        var (client, userId) = await _host.LoggedInAsync();
        await using (var db = _host.NewDb())
        {
            var row = new UserService { UserId = userId, ServiceId = "fake", ExternalAccount = "octocat" };
            _host.Protector.SetTokens(row, "at-seed", "rt-seed");
            db.UserServices.Add(row);
            await db.SaveChangesAsync();
        }
        (await PutAsync(client, "vault", Key)).EnsureSuccessStatusCode();

        Assert.Equal(new ConnectionStatusResponse("fake", true, "connected", "octocat", "user_grant"),
            await StatusAsync(client, "fake"));
        var body = await client.GetStringAsync("/connections");
        Assert.DoesNotContain("at-seed", body);
        Assert.DoesNotContain("rt-seed", body);
    }

    [Fact]
    public async Task A_key_belongs_to_the_account_that_stored_it()
    {
        var (owner, _) = await _host.LoggedInAsync();
        var (other, _) = await _host.LoggedInAsync();

        (await PutAsync(owner, "vault", Key)).EnsureSuccessStatusCode();

        Assert.Equal("not_connected", (await StatusAsync(other, "vault")).Status);
        await OAuthTestHost.AssertProblem(
            await other.DeleteAsync("/connections/vault"), HttpStatusCode.NotFound, "service_not_connected");
        Assert.Equal("connected", (await StatusAsync(owner, "vault")).Status);
    }

    [Theory]
    [InlineData("nope", HttpStatusCode.NotFound, "unknown_service")]
    [InlineData("fake", HttpStatusCode.Conflict, "service_takes_no_key")]
    [InlineData("github", HttpStatusCode.Conflict, "service_takes_no_key")]
    [InlineData("discord", HttpStatusCode.Conflict, "service_takes_no_key")]
    [InlineData("timer", HttpStatusCode.Conflict, "service_takes_no_key")]
    public async Task A_key_for_a_service_that_takes_none_is_refused_and_not_stored(
        string serviceId, HttpStatusCode status, string code)
    {
        var (client, userId) = await _host.LoggedInAsync();

        var answer = await PutAsync(client, serviceId, Key);

        await OAuthTestHost.AssertProblem(answer, status, code);
        Assert.DoesNotContain(Key, await answer.Content.ReadAsStringAsync());
        await using var db = _host.NewDb();
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
    }

    [Theory]
    [InlineData(null, ValidationCodes.MissingField)]
    [InlineData("  ", ValidationCodes.EmptyValue)]
    [InlineData("two words", ValidationCodes.BadFormat)]
    [InlineData("line\r\nX-Evil: 1", ValidationCodes.BadFormat)]
    [InlineData("clé", ValidationCodes.BadFormat)]
    public async Task A_key_that_cannot_be_one_is_a_400_and_leaves_the_stored_key_alone(string? key, string code)
    {
        var (client, userId) = await _host.LoggedInAsync();
        (await PutAsync(client, "vault", Key)).EnsureSuccessStatusCode();

        var answer = await PutAsync(client, "vault", key);

        await AssertInvalidAsync(answer, code);
        Assert.Equal(Key, await NodeTokenAsync(userId));
    }

    [Fact]
    public async Task A_key_has_a_maximum_length()
    {
        var (client, _) = await _host.LoggedInAsync();

        var longest = await PutAsync(client, "vault", new string('k', ConnectionEndpoints.MaxApiKeyLength));
        var tooLong = await PutAsync(client, "vault", new string('k', ConnectionEndpoints.MaxApiKeyLength + 1));

        Assert.Equal(HttpStatusCode.NoContent, longest.StatusCode);
        await AssertInvalidAsync(tooLong, ValidationCodes.OutOfRange);
    }

    [Fact]
    public async Task Storing_a_key_needs_an_account_that_still_exists()
    {
        var anonymous = await PutAsync(_host.Factory.CreateClient(), "vault", Key);
        var (client, _) = await _host.LoggedInAsync();
        (await client.DeleteAsync("/me")).EnsureSuccessStatusCode();

        var deleted = await PutAsync(client, "vault", Key);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deleted.StatusCode);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string serviceId, string? key) =>
        client.PutAsJsonAsync($"/connections/{serviceId}", new { apiKey = key });

    private static async Task<ConnectionStatusResponse> StatusAsync(HttpClient client, string serviceId)
    {
        var listed = await client.GetFromJsonAsync<List<ConnectionStatusResponse>>("/connections");
        return Assert.Single(listed!, s => s.ServiceId == serviceId);
    }

    private static async Task AssertInvalidAsync(HttpResponseMessage answer, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        var body = JsonNode.Parse(await answer.Content.ReadAsStringAsync())!;
        Assert.Equal(code, (string?)Assert.Single(body["codes"]!["apiKey"]!.AsArray()));
    }

    // Single: a second row for the same service fails here.
    private async Task<UserService> RowAsync(Guid userId)
    {
        await using var db = _host.NewDb();
        return await db.UserServices.SingleAsync(s => s.UserId == userId && s.ServiceId == "vault");
    }

    // What a node does on every run: read the stored credential through the engine's accessor.
    private Task<string> NodeTokenAsync(Guid userId) =>
        new StoredConnection(_host.Factory.Services.GetRequiredService<IServiceScopeFactory>(), userId, "vault")
            .GetAccessTokenAsync(CancellationToken.None);
}
