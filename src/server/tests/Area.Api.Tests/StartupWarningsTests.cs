using Microsoft.Extensions.Configuration;

namespace Area.Api.Tests;

/// <summary>
/// The two silent degradations named in StartupWarnings: what each one covers, and the fact that a
/// configured stack says nothing at all. A warning nobody can turn off is noise, so silence matters here
/// as much as the message.
/// </summary>
public class StartupWarningsTests
{
    private static IConfiguration Config(string? secret, string? githubToken) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = secret,
            ["GITHUB_TOKEN"] = githubToken,
        }).Build();

    [Fact]
    public void An_unconfigured_stack_names_both_gaps_and_how_to_close_them()
    {
        var warnings = StartupWarnings.Describe(Config("", "")).ToList();

        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("JWT_SECRET", StringComparison.Ordinal)
                                      && w.Contains("logs every user out", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("GITHUB_TOKEN", StringComparison.Ordinal)
                                      && w.Contains("60", StringComparison.Ordinal));
    }

    [Fact]
    public void A_configured_secret_and_token_leave_the_log_clean()
    {
        var warnings = StartupWarnings.Describe(Config(new string('k', 48), "ghp_demo"));

        Assert.Empty(warnings);
    }

    [Fact]
    public void Whitespace_where_a_secret_should_be_counts_as_absent()
    {
        var warnings = StartupWarnings.Describe(Config("   ", "ghp_demo"));

        Assert.Equal(["Jwt:Secret is empty: login tokens are signed with a key drawn at random on "
                      + "every start, so a restart logs every user out. Set JWT_SECRET (openssl rand -base64 48)."],
            warnings);
    }
}
