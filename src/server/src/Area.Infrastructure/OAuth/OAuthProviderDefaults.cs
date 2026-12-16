namespace Area.Infrastructure.OAuth;

/// <summary>Documented values of the providers we know, so a deployment only sets its credentials.</summary>
internal sealed record OAuthProviderDefaults(
    string? ServiceId,
    string? AuthorizationEndpoint,
    string? TokenEndpoint,
    string? UserInfoEndpoint,
    string? Scopes,
    IReadOnlyDictionary<string, string> AuthorizationParameters)
{
    private static readonly OAuthProviderDefaults Unknown = new(null, null, null, null, null,
        new Dictionary<string, string>());

    // Google: https://developers.google.com/identity/protocols/oauth2/web-server
    // access_type=offline + prompt=consent make Google return a refresh token on every consent.
    private static readonly OAuthProviderDefaults Google = new(
        "gmail",
        "https://accounts.google.com/o/oauth2/v2/auth",
        "https://oauth2.googleapis.com/token",
        "https://openidconnect.googleapis.com/v1/userinfo",
        "openid email https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.send "
        + "https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/spreadsheets "
        + "https://www.googleapis.com/auth/drive.file https://www.googleapis.com/auth/tasks",
        new Dictionary<string, string> { ["access_type"] = "offline", ["prompt"] = "consent" });

    // Signing in with Google (OpenID Connect): who the user is, nothing more. No refresh token is asked
    // for, and select_account lets someone with two Google accounts pick one.
    private static readonly OAuthProviderDefaults GoogleLogin = new(
        null,
        "https://accounts.google.com/o/oauth2/v2/auth",
        "https://oauth2.googleapis.com/token",
        "https://openidconnect.googleapis.com/v1/userinfo",
        "openid email profile",
        new Dictionary<string, string> { ["prompt"] = "select_account" });

    public static OAuthProviderDefaults For(string providerId) => providerId == "google" ? Google : Unknown;

    public static OAuthProviderDefaults ForLogin(string providerId) => providerId == "google" ? GoogleLogin : Unknown;
}
