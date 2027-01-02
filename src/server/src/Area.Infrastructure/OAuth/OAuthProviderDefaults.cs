namespace Area.Infrastructure.OAuth;

/// <summary>Documented values of the providers we know, so a deployment only sets its credentials.</summary>
internal sealed record OAuthProviderDefaults(
    string? ServiceId,
    string? AuthorizationEndpoint,
    string? TokenEndpoint,
    string? UserInfoEndpoint,
    string? RevocationEndpoint,
    string? Scopes,
    IReadOnlyDictionary<string, string> AuthorizationParameters)
{
    private static readonly OAuthProviderDefaults Unknown = new(null, null, null, null, null, null,
        new Dictionary<string, string>());

    // Google: https://developers.google.com/identity/protocols/oauth2/web-server
    // access_type=offline + prompt=consent make Google return a refresh token on every consent.
    private static readonly OAuthProviderDefaults Google = new(
        "gmail",
        "https://accounts.google.com/o/oauth2/v2/auth",
        "https://oauth2.googleapis.com/token",
        "https://openidconnect.googleapis.com/v1/userinfo",
        // Google's revoke takes the token in a form field and answers 200 when it accepts it.
        "https://oauth2.googleapis.com/revoke",
        "openid email https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.send",
        new Dictionary<string, string> { ["access_type"] = "offline", ["prompt"] = "consent" });

    // Signing in with Google (OpenID Connect): who the user is, nothing more. No refresh token is asked
    // for, and select_account lets someone with two Google accounts pick one.
    private static readonly OAuthProviderDefaults GoogleLogin = new(
        null,
        "https://accounts.google.com/o/oauth2/v2/auth",
        "https://oauth2.googleapis.com/token",
        "https://openidconnect.googleapis.com/v1/userinfo",
        null,
        "openid email profile",
        new Dictionary<string, string> { ["prompt"] = "select_account" });

    // GitHub OAuth App: https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps
    // public_repo lets github.comment_issue write on public repositories; reading them needs no scope.
    // The userinfo endpoint answers the login the services screen shows.
    private static readonly OAuthProviderDefaults GitHub = new(
        "github",
        "https://github.com/login/oauth/authorize",
        "https://github.com/login/oauth/access_token",
        "https://api.github.com/user",
        // An OAuth App publishes no revocation endpoint: only a GitHub App can revoke a grant.
        null,
        "public_repo",
        new Dictionary<string, string>());

    public static OAuthProviderDefaults For(string providerId) => providerId switch
    {
        "google" => Google,
        "github" => GitHub,
        _ => Unknown,
    };

    public static OAuthProviderDefaults ForLogin(string providerId) => providerId == "google" ? GoogleLogin : Unknown;
}
