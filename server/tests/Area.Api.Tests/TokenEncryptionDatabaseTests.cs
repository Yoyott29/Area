using System.Security.Cryptography;
using System.Text;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Area.Api.Tests;

/// <summary>
/// SEC-CRYPTO evidence on a real PostgreSQL: the bytes the database holds for a linked service
/// never contain the provider token, and the application still reads it back.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TokenEncryptionDatabaseTests : IAsyncLifetime
{
    private const string AccessToken = "gho_AccessTokenThatMustNeverBeStoredInClear";
    private const string RefreshToken = "ghr_RefreshTokenThatMustNeverBeStoredInClear";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19")
        .WithDatabase("area")
        .WithUsername("area")
        .WithPassword("area-test")
        .Build();

    private readonly TokenProtector _protector =
        new(new Dictionary<byte, byte[]> { [1] = RandomNumberGenerator.GetBytes(32) });

    public Task InitializeAsync() => _postgres.StartAsync();

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task The_token_columns_hold_ciphertext_only()
    {
        await using var db = new AreaDb(
            new DbContextOptionsBuilder<AreaDb>().UseNpgsql(_postgres.GetConnectionString()).Options);
        await db.Database.MigrateAsync();
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var row = new UserService { UserId = user.Id, ServiceId = "github", ExternalAccount = "octocat" };
        _protector.SetTokens(row, AccessToken, RefreshToken);
        db.UserServices.Add(row);
        await db.SaveChangesAsync();

        // Read the columns as PostgreSQL stores them, around EF Core and its change tracker.
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT access_token_enc, refresh_token_enc, key_version FROM user_services WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", row.Id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        var access = (byte[])reader[0];
        var refresh = (byte[])reader[1];

        foreach (var stored in new[] { access, refresh })
        {
            var asText = Encoding.Latin1.GetString(stored);
            Assert.DoesNotContain(AccessToken, asText, StringComparison.Ordinal);
            Assert.DoesNotContain(RefreshToken, asText, StringComparison.Ordinal);
            Assert.DoesNotContain("TokenThatMustNever", asText, StringComparison.Ordinal);
            Assert.Equal(1, stored[0]);
        }
        Assert.Equal(1, reader.GetInt32(2));

        var reloaded = new UserService { ServiceId = "github", AccessTokenEnc = access, RefreshTokenEnc = refresh };
        Assert.Equal(AccessToken, _protector.ReadAccessToken(reloaded));
        Assert.Equal(RefreshToken, _protector.ReadRefreshToken(reloaded));
    }
}
