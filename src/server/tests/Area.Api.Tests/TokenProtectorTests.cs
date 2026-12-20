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
    public void A_blob_copied_from_another_row_opens_because_the_row_is_not_authenticated()
    {
        var protector = Protector(NewKey());
        var source = new UserService { UserId = Guid.NewGuid(), ServiceId = "github" };
        var target = new UserService { UserId = Guid.NewGuid(), ServiceId = "gmail" };
        protector.SetTokens(source, Secret, null);
        protector.SetTokens(target, "ggl_the_row_had_its_own_token", null);

        // The authenticated data is the version byte alone: nothing binds a blob to the user, the
        // service or the row it was written for. The copy opens and serves the source's token, which
        // is a limit of the layout and not a guarantee, see
        // documentation/security/token-encryption-evidence.md.
        target.AccessTokenEnc = source.AccessTokenEnc;

        Assert.Equal(Secret, protector.ReadAccessToken(target));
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

    private static IConfiguration Config(params (string Name, byte[]? Key)[] keys) =>
        new ConfigurationBuilder().AddInMemoryCollection(
            keys.ToDictionary(k => k.Name, k => k.Key is null ? null : Convert.ToBase64String(k.Key))).Build();

    private static string Version(int version) => $"{TokenProtector.KeysConfigSection}:{version}";

    [Fact]
    public void A_payload_written_with_the_old_key_opens_once_a_second_key_is_configured()
    {
        var (oldKey, newKey) = (NewKey(), NewKey());
        var row = new UserService { ServiceId = "github" };
        TokenProtector.FromConfiguration(Config((Version(1), oldKey))).SetTokens(row, Secret, "refresh-me");

        var rotated = TokenProtector.FromConfiguration(Config((Version(1), oldKey), (Version(2), newKey)));

        Assert.Equal(Secret, rotated.ReadAccessToken(row));
        Assert.Equal("refresh-me", rotated.ReadRefreshToken(row));
    }

    [Fact]
    public void A_fresh_payload_is_written_with_the_active_key_and_carries_its_version()
    {
        var (oldKey, newKey) = (NewKey(), NewKey());
        var rotated = TokenProtector.FromConfiguration(Config((Version(1), oldKey), (Version(2), newKey)));
        var row = new UserService { ServiceId = "github" };

        rotated.SetTokens(row, Secret, "refresh-me");

        Assert.Equal(2, rotated.CurrentVersion);
        Assert.Equal(2, row.KeyVersion);
        Assert.Equal(2, row.AccessTokenEnc[0]);
        Assert.Equal(2, row.RefreshTokenEnc![0]);
        // The new key alone opens it: the blob was not written with the old one.
        Assert.Equal(Secret, TokenProtector.FromConfiguration(Config((Version(2), newKey))).ReadAccessToken(row));
        Assert.Throws<InvalidOperationException>(
            () => TokenProtector.FromConfiguration(Config((Version(1), oldKey))).ReadAccessToken(row));
    }

    [Fact]
    public void Dropping_the_old_key_makes_the_old_payloads_unreadable()
    {
        var (oldKey, newKey) = (NewKey(), NewKey());
        var row = new UserService { ServiceId = "github" };
        TokenProtector.FromConfiguration(Config((Version(1), oldKey))).SetTokens(row, Secret, null);

        var retired = TokenProtector.FromConfiguration(Config((Version(2), newKey)));

        var error = Assert.Throws<InvalidOperationException>(() => retired.ReadAccessToken(row));
        Assert.Contains("No token key for version 1", error.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void With_one_key_configured_it_is_the_active_key_and_there_is_nothing_to_rotate()
    {
        var protector = TokenProtector.FromConfiguration(Config((Version(1), NewKey())));
        var blob = protector.Encrypt(Secret);

        Assert.Equal(1, protector.CurrentVersion);
        Assert.Equal(1, blob[0]);
        Assert.Equal(Secret, protector.Decrypt(blob));
    }

    [Fact]
    public void The_single_key_variable_stays_version_1_next_to_a_newer_key()
    {
        var (oldKey, newKey) = (NewKey(), NewKey());
        var row = new UserService { ServiceId = "github" };
        TokenProtector.FromConfiguration(Config(Convert.ToBase64String(oldKey), TokenProtector.KeyEnvironmentVariable))
            .SetTokens(row, Secret, null);
        var settings = new Dictionary<string, string?>
        {
            [TokenProtector.KeyEnvironmentVariable] = Convert.ToBase64String(oldKey),
            [Version(2)] = Convert.ToBase64String(newKey),
        };

        var rotated = TokenProtector.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

        Assert.Equal(2, rotated.CurrentVersion);
        Assert.Equal(Secret, rotated.ReadAccessToken(row));
    }

    [Fact]
    public void A_blank_entry_in_the_list_is_ignored_and_a_list_alone_is_enough()
    {
        var protector = TokenProtector.FromConfiguration(Config((Version(1), null), (Version(3), NewKey())));

        Assert.Equal(3, protector.CurrentVersion);
    }

    [Theory]
    [InlineData("Area:TokenEncryption:Keys:0", "from 1 to 255")]
    [InlineData("Area:TokenEncryption:Keys:256", "from 1 to 255")]
    [InlineData("Area:TokenEncryption:Keys:next", "from 1 to 255")]
    public void A_key_named_by_an_impossible_version_stops_the_start(string name, string expected)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => TokenProtector.FromConfiguration(Config((name, NewKey()))));

        Assert.Contains(name, error.Message, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_malformed_key_in_the_list_is_named_and_never_echoed()
    {
        var settings = new Dictionary<string, string?> { [Version(1)] = Convert.ToBase64String(NewKey()), [Version(2)] = "c2hvcnQ=" };

        var error = Assert.Throws<InvalidOperationException>(
            () => TokenProtector.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));

        Assert.Contains(Version(2), error.Message, StringComparison.Ordinal);
        Assert.Contains("must decode to 32 bytes", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("c2hvcnQ=", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void One_version_defined_twice_stops_the_start()
    {
        var settings = new Dictionary<string, string?>
        {
            [TokenProtector.KeyConfigKey] = Convert.ToBase64String(NewKey()),
            [Version(1)] = Convert.ToBase64String(NewKey()),
        };

        var error = Assert.Throws<InvalidOperationException>(
            () => TokenProtector.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));

        Assert.Contains("version 1 is defined twice", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_with_only_blank_entries_is_no_key_at_all()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => TokenProtector.FromConfiguration(Config((Version(1), null), (Version(2), null))));

        Assert.Contains(TokenProtector.KeyEnvironmentVariable, error.Message, StringComparison.Ordinal);
        Assert.Contains("is not set", error.Message, StringComparison.Ordinal);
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
