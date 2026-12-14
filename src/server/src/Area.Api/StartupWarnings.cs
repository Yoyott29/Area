namespace Area.Api;

/// <summary>
/// Two degradations the stack otherwise accepts in silence, and that show up later as a symptom nobody
/// can explain: a room logged out between two parts of a demo, or a workflow that simply stops firing
/// because the anonymous GitHub quota is spent. They are named once, at start, where the operator is
/// looking. Neither stops anything: a demo machine without a GitHub token is a reasonable choice, it
/// just has to be a known one.
/// </summary>
public static class StartupWarnings
{
    /// <summary>What the configuration leaves weak, empty when it leaves nothing.</summary>
    public static IEnumerable<string> Describe(IConfiguration configuration)
    {
        // Jwt:Secret is what the server reads; JWT_SECRET is the name in .env, translated by compose.
        if (string.IsNullOrWhiteSpace(configuration["Jwt:Secret"]))
        {
            yield return "Jwt:Secret is empty: login tokens are signed with a key drawn at random on "
                + "every start, so a restart logs every user out. Set JWT_SECRET (openssl rand -base64 48).";
        }

        if (string.IsNullOrWhiteSpace(configuration["GITHUB_TOKEN"]))
        {
            yield return "GITHUB_TOKEN is empty: GitHub calls go unauthenticated and are capped at 60 "
                + "per hour for the whole stack, which one workflow polling every minute already spends.";
        }
    }
}
