using System.Net.Http.Headers;
using System.Net.Http.Json;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace Area.Api.Tests;

/// <summary>The API on a real PostgreSQL (Docker), started once per test class.</summary>
public sealed class ApiDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19")
        .WithDatabase("area")
        .WithUsername("area")
        .WithPassword("area-test")
        .Build();

    private WebApplicationFactory<Program>? _factory;

    public WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("The fixture has not started.");

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseSetting("ConnectionStrings:Database", _postgres.GetConnectionString()));
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
        await _postgres.DisposeAsync();
    }

    public HttpClient Client() => Factory.CreateClient();

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    /// <summary>A client logged in as a new account.</summary>
    public async Task<HttpClient> LoggedInClientAsync(string? email = null)
    {
        email ??= NewEmail();
        var client = Client();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }
}
