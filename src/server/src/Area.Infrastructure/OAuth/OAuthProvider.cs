using Microsoft.Extensions.Configuration;

namespace Area.Infrastructure.OAuth;

/// <summary>
/// One OAuth2 provider: where to send the user, where to trade the code, and who we are to it.
/// ServiceId is the AREA service the grant belongs to (the google provider connects "gmail").
/// RevocationEndpoint is null when the provider publishes none, which is the case of GitHub: a grant
/// given back there stops being used here and stays valid at the provider until it expires.
/// </summary>
public sealed record OAuthProvider(
    string Id,
    string ServiceId,
    string AuthorizationEndpoint,
    string TokenEndpoint,
    string? UserInfoEndpoint,
    string? RevocationEndpoint,
    string ClientId,
    string ClientSecret,
    string RedirectUri,
    string Scopes,
    IReadOnlyDictionary<string, string> AuthorizationParameters);

/// <summary>
/// The providers that are configured. Configuration lives under Area:OAuth:{provider}:
/// ClientId, ClientSecret, RedirectUri (all three needed to switch it on), and optionally
/// ServiceId, AuthorizationEndpoint, TokenEndpoint, UserInfoEndpoint, RevocationEndpoint,
/// Scopes (space separated), and AuthParameters:{name}. Endpoints are plain settings so a test
/// can aim at a fake server.
/// </summary>
public sealed class OAuthProviders
{
    public const string Section = "Area:OAuth";

    private readonly Dictionary<string, OAuthProvider> _byService;

    public OAuthProviders(IEnumerable<OAuthProvider> providers)
    {
        _byService = new Dictionary<string, OAuthProvider>(StringComparer.Ordinal);
        foreach (var provider in providers)
        {
            // One service id has one provider: say which two fight over it instead of a raw key error.
            if (!_byService.TryAdd(provider.ServiceId, provider))
            {
                throw new InvalidOperationException(
                    $"OAuth providers '{_byService[provider.ServiceId].Id}' and '{provider.Id}' both serve "
                    + $"service '{provider.ServiceId}'; at most one provider may serve a service id.");
            }
        }
    }

    public IReadOnlyCollection<OAuthProvider> All => _byService.Values;

    public OAuthProvider? ForService(string serviceId) => _byService.GetValueOrDefault(serviceId);

    /// <summary>Providers with no ClientId, ClientSecret and RedirectUri stay off; a half-filled one stops
    /// the start.</summary>
    public static OAuthProviders FromConfiguration(IConfiguration configuration) => new(
        configuration.GetSection(Section).GetChildren()
            .Select(section => Parse(section, OAuthProviderDefaults.For(section.Key.ToLowerInvariant())))
            .OfType<OAuthProvider>());

    /// <summary>One provider section, or null when its ClientId, ClientSecret and RedirectUri are all empty.
    /// Shared with the login providers, which read the same keys under another section.</summary>
    internal static OAuthProvider? Parse(IConfigurationSection section, OAuthProviderDefaults known)
    {
        var id = section.Key.ToLowerInvariant();
        var (clientId, secret, redirect) = (section["ClientId"], section["ClientSecret"], section["RedirectUri"]);
        var filled = new[] { clientId, secret, redirect }.Count(v => !string.IsNullOrWhiteSpace(v));
        if (filled == 0)
        {
            return null;
        }
        if (filled < 3)
        {
            throw new InvalidOperationException(
                $"OAuth provider '{id}' needs ClientId, ClientSecret and RedirectUri together.");
        }

        var parameters = new Dictionary<string, string>(known.AuthorizationParameters);
        foreach (var extra in section.GetSection("AuthParameters").GetChildren())
        {
            parameters[extra.Key] = extra.Value ?? "";
        }
        return new OAuthProvider(
            id,
            Pick(section["ServiceId"], known.ServiceId) ?? id,
            Url(id, "AuthorizationEndpoint", Pick(section["AuthorizationEndpoint"], known.AuthorizationEndpoint)),
            Url(id, "TokenEndpoint", Pick(section["TokenEndpoint"], known.TokenEndpoint)),
            Pick(section["UserInfoEndpoint"], known.UserInfoEndpoint) is { Length: > 0 } info
                ? Url(id, "UserInfoEndpoint", info)
                : null,
            Pick(section["RevocationEndpoint"], known.RevocationEndpoint) is { Length: > 0 } revoke
                ? Url(id, "RevocationEndpoint", revoke)
                : null,
            clientId!.Trim(),
            secret!.Trim(),
            Url(id, "RedirectUri", redirect!.Trim()),
            string.Join(' ', (Pick(section["Scopes"], known.Scopes) ?? "")
                .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)),
            parameters);
    }

    private static string? Pick(params string?[] candidates) =>
        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();

    internal static string Url(string id, string name, string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"OAuth provider '{id}': {name} must be an absolute http(s) URL.");
        }
        return value!;
    }
}
