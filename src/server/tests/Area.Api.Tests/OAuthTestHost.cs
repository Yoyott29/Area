using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Web;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Area.Api.Tests;

/// <summary>
/// The API on the fixture's PostgreSQL with two OAuth providers pointed at a fake server:
/// "fake" (has a userinfo endpoint) and "plain" (has none). No credential, no network.
/// </summary>
public sealed class OAuthTestHost
{
    /// <param name="configure">Applied after the fake providers: more settings, more test services.</param>
    public OAuthTestHost(ApiDatabaseFixture api, Action<IWebHostBuilder>? configure = null)
    {
        Api = api;
        Factory = api.Factory.WithWebHostBuilder(host =>
        {
            foreach (var id in new[] { "fake", "plain" })
            {
                host.UseSetting($"Area:OAuth:{id}:ClientId", "client-123")
                    .UseSetting($"Area:OAuth:{id}:ClientSecret", "secret-xyz")
                    .UseSetting($"Area:OAuth:{id}:RedirectUri", FakeOAuthServer.RedirectUri)
                    .UseSetting($"Area:OAuth:{id}:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
                    .UseSetting($"Area:OAuth:{id}:TokenEndpoint", FakeOAuthServer.TokenUrl)
                    .UseSetting($"Area:OAuth:{id}:Scopes", "read write");
            }
            host.UseSetting("Area:OAuth:fake:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl);
            // "plain" has neither userinfo nor revocation endpoint, so both answers of a disconnect exist here.
            host.UseSetting("Area:OAuth:fake:RevocationEndpoint", FakeOAuthServer.RevokeUrl);
            host.ConfigureTestServices(services => services.AddSingleton(Provider.Client()));
            configure?.Invoke(host);
        });
    }

    public ApiDatabaseFixture Api { get; }

    public WebApplicationFactory<Program> Factory { get; }

    public FakeOAuthServer Provider { get; } = new();

    public TokenProtector Protector => Factory.Services.GetRequiredService<TokenProtector>();

    public AreaDb NewDb() => new(new DbContextOptionsBuilder<AreaDb>()
        .UseNpgsql(Factory.Services.GetRequiredService<AreaDataOptions>().ConnectionString).Options);

    public ConnectionTokens Tokens(TimeProvider clock, OAuthTokenClient? client = null) => new(
        NewDb(), Protector, new OAuthProviders([FakeOAuthServer.Provider()]),
        client ?? Provider.Client(), clock, NullLogger<ConnectionTokens>.Instance);

    /// <summary>A user with a "fake" connection holding old-access / old-refresh, expiring at start + expiresIn
    /// (never when null).</summary>
    public async Task<Guid> SeedAsync(DateTimeOffset start, TimeSpan? expiresIn, string? refreshToken = "old-refresh")
    {
        await using var db = NewDb();
        var user = new User { Email = ApiDatabaseFixture.NewEmail() };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var row = new UserService
        {
            UserId = user.Id,
            ServiceId = "fake",
            ExternalAccount = "octo@example.com",
            ExpiresAt = expiresIn is { } span ? start + span : null,
            Scopes = "read write",
        };
        Protector.SetTokens(row, "old-access", refreshToken);
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A client of this host (the one with the providers), logged in as a new account, plus its id.</summary>
    public async Task<(HttpClient Client, Guid UserId)> LoggedInAsync()
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = Factory.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse")))
            .EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var me = (await client.GetFromJsonAsync<UserResponse>("/me"))!;
        return (client, me.Id);
    }

    /// <summary>Calls start and returns the state the provider URL carries.</summary>
    public static async Task<(string State, Uri Url)> StartAsync(HttpClient client, string serviceId)
    {
        var started = await client.GetFromJsonAsync<AuthorizationStartResponse>($"/connections/{serviceId}/start");
        var url = new Uri(started!.AuthorizationUrl);
        return (HttpUtility.ParseQueryString(url.Query)["state"]!, url);
    }

    /// <summary>What the provider's redirect does: no bearer token, just the query string.</summary>
    public Task<HttpResponseMessage> CallbackAsync(string query) =>
        Factory.CreateClient().GetAsync($"/connections/callback?{query}");

    /// <summary>Reads the token columns as PostgreSQL stores them, around EF Core.</summary>
    public async Task<(byte[] Access, byte[]? Refresh, int KeyVersion)> RawTokensAsync(Guid userId, string serviceId)
    {
        var connectionString = Factory.Services.GetRequiredService<AreaDataOptions>().ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT access_token_enc, refresh_token_enc, key_version FROM user_services "
            + "WHERE user_id = @user AND service_id = @service", connection);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("service", serviceId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return ((byte[])reader[0], reader.IsDBNull(1) ? null : (byte[])reader[1], reader.GetInt32(2));
    }

    public async Task AssertNothingStoredAsync(Guid userId, string state)
    {
        await using var db = NewDb();
        Assert.False(await db.UserServices.AnyAsync(s => s.UserId == userId));
        Assert.False(await db.OAuthStates.AnyAsync(s => s.State == state));
    }

    public static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(code, (string?)JsonNode.Parse(body)!["code"]);
        Assert.DoesNotContain("<script>", body);
    }
}
