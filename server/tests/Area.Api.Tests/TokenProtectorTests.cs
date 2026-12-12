using System.Security.Cryptography;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.Extensions.Configuration;

namespace Area.Api.Tests;

/// <summary>SEC-CRYPTO evidence: what TokenProtector guarantees without a database.</summary>
public sealed class TokenProtectorTests
{
    private const string Secret = "gho_16C7e42F292c6912E7710c838347Ae178B4a";

    private static byte[] NewKey() => RandomNumberGenerator.GetBytes(32);

    private static TokenProtector Protector(params byte[][] keys) =>
        new(keys.Select((key, i) => (Version: (byte)(i + 1), key)).ToDictionary(k => k.Version, k => k.key));

    private static IConfiguration Config(string? key, string name = TokenProtector.KeyConfigKey) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [name] = key }).Build();

    [Fact]
    public void A_token_survives_the_round_trip()
    {
        var protector = Protector(NewKey());

        Assert.Equal(Secret, protector.Decrypt(protector.Encrypt(Secret)));
    }

    [Fact]
    public void The_same_token_never_gives_the_same_blob()
    {
        var protector = Protector(NewKey());

        Assert.NotEqual(protector.Encrypt(Secret), protector.Encrypt(Secret));
    }

    [Fact]
    public void Every_flipped_byte_is_refused()
    {
        var protector = Protector(NewKey());
        var blob = protector.Encrypt(Secret);

        for (var i = 0; i < blob.Length; i++)
        {
            var tampered = blob.ToArray();
            tampered[i] ^= 0x01;
            Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(tampered));
        }
    }

    [Fact]
    public void A_truncated_blob_or_one_from_another_key_is_refused()
    {
        var protector = Protector(NewKey());
        var blob = protector.Encrypt(Secret);

        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(blob[..^1]));
        Assert.ThrowsAny<CryptographicException>(() => protector.Decrypt(blob[..5]));
        Assert.ThrowsAny<CryptographicException>(() => Protector(NewKey()).Decrypt(blob));
    }

    [Fact]
    public void A_failed_read_names_the_service_and_the_user()
    {
        var protector = Protector(NewKey());
        var row = new UserService { UserId = Guid.NewGuid(), ServiceId = "github" };
        protector.SetTokens(row, Secret, null);
        row.AccessTokenEnc[^1] ^= 0x01;

        var error = Assert.Throws<InvalidOperationException>(() => protector.ReadAccessToken(row));

        Assert.Contains("github", error.Message, StringComparison.Ordinal);
        Assert.Contains(row.UserId.ToString(), error.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<CryptographicException>(error.InnerException);
    }

    [Fact]
    public void Rotation_reads_v1_rows_and_writes_with_the_newest_key()
    {
        var oldKey = NewKey();
        var row = new UserService { ServiceId = "github" };
        Protector(oldKey).SetTokens(row, Secret, "refresh-me");
        Assert.Equal(1, row.KeyVersion);

        var rotated = Protector(oldKey, NewKey());
        Assert.Equal(Secret, rotated.ReadAccessToken(row));
        Assert.Equal("refresh-me", rotated.ReadRefreshToken(row));

        rotated.SetTokens(row, Secret, null);
        Assert.Equal(2, row.KeyVersion);
        Assert.Equal(2, row.AccessTokenEnc[0]);
        Assert.Null(row.RefreshTokenEnc);
    }

    [Theory]
    [InlineData(null, "is not set")]
    [InlineData("  ", "is not set")]
    [InlineData("not base64!", "not valid base64")]
    [InlineData("c2hvcnQ=", "must decode to 32 bytes")]
    public void A_missing_or_malformed_key_says_what_to_fix(string? key, string expected)
    {
        var error = Assert.Throws<InvalidOperationException>(() => TokenProtector.FromConfiguration(Config(key)));

        Assert.Contains(TokenProtector.KeyEnvironmentVariable, error.Message, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_environment_variable_name_is_accepted()
    {
        var config = Config(ApiDatabaseFixture.TestKey, TokenProtector.KeyEnvironmentVariable);

        Assert.Equal(1, TokenProtector.FromConfiguration(config).CurrentVersion);
    }

    [Fact]
    public void The_server_does_not_start_with_a_database_and_no_key()
    {
        var config = Config("Host=localhost;Database=area", "ConnectionStrings:Database");

        var error = Assert.Throws<InvalidOperationException>(
            () => new Microsoft.Extensions.DependencyInjection.ServiceCollection().AddAreaData(config));

        Assert.Contains(TokenProtector.KeyEnvironmentVariable, error.Message, StringComparison.Ordinal);
    }
}
