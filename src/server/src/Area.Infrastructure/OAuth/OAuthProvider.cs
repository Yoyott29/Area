using Microsoft.Extensions.Configuration;

namespace Area.Infrastructure.OAuth;

/// <summary>
/// One OAuth2 provider: where to send the user, where to trade the code, and who we are to it.
/// ServiceId is the AREA service the grant belongs to (the google provider connects "gmail").
/// A fallback provider serves its service only while no other provider does (the demo provider).
/// </summary>
public sealed record OAuthProvider(
    string Id,
    string ServiceId,
    string AuthorizationEndpoint,
    string TokenEndpoint,
    string? UserInfoEndpoint,
    string ClientId,
    string ClientSecret,
    string RedirectUri,
    string Scopes,
    IReadOnlyDictionary<string, string> AuthorizationParameters,
    bool Fallback = false);

/// <summary>
/// The providers that are configured. Configuration lives under Area:OAuth:{provider}:
/// ClientId, ClientSecret, RedirectUri (all three needed to switch it on), and optionally
/// ServiceId, AuthorizationEndpoint, TokenEndpoint, UserInfoEndpoint, Scopes (space separated),
/// AuthParameters:{name} and Fallback (true: give the service up to any other provider of it). Endpoints are plain settings so a test can aim at a fake server.
/// </summary>
public sealed class OAuthProviders
{
    public const string Section = "Area:OAuth";

    private readonly Dictionary<string, OAuthProvider> _byService;

    public OAuthProviders(IEnumerable<OAuthProvider> providers)
    {
        _byService = new Dictionary<string, OAuthProvider>(StringComparer.Ordinal);
        // Real providers first, so a fallback only takes a service nobody else serves.
        foreach (var provider in providers.OrderBy(p => p.Fallback))
        {
            // One service id has one provider: say which two fight over it instead of a raw key error.
            if (!_byService.TryAdd(provider.ServiceId, provider))
            {
                if (provider.Fallback && !_byService[provider.ServiceId].Fallback)
                {
                    continue;
                }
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
    public static OAuthProviders FromConfiguration(IConfiguration configuration)
    {
        var providers = new List<OAuthProvider>();
        foreach (var section in configuration.GetSection(Section).GetChildren())
        {
            var id = section.Key.ToLowerInvariant();
            var known = OAuthProviderDefaults.For(id);
            var (clientId, secret, redirect) = (section["ClientId"], section["ClientSecret"], section["RedirectUri"]);
            var filled = new[] { clientId, secret, redirect }.Count(v => !string.IsNullOrWhiteSpace(v));
            if (filled == 0)
            {
                continue;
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
            providers.Add(new OAuthProvider(
                id,
                Pick(section["ServiceId"], known.ServiceId) ?? id,
                Url(id, "AuthorizationEndpoint", Pick(section["AuthorizationEndpoint"], known.AuthorizationEndpoint)),
                Url(id, "TokenEndpoint", Pick(section["TokenEndpoint"], known.TokenEndpoint)),
                Pick(section["UserInfoEndpoint"], known.UserInfoEndpoint) is { Length: > 0 } info
                    ? Url(id, "UserInfoEndpoint", info)
                    : null,
                clientId!.Trim(),
                secret!.Trim(),
                Url(id, "RedirectUri", redirect!.Trim()),
                string.Join(' ', (Pick(section["Scopes"], known.Scopes) ?? "")
                    .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)),
                parameters,
                bool.TryParse(section["Fallback"], out var fallback) && fallback));
        }
        return new OAuthProviders(providers);
    }

    private static string? Pick(params string?[] candidates) =>
        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();

    private static string Url(string id, string name, string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"OAuth provider '{id}': {name} must be an absolute http(s) URL.");
        }
        return value!;
    }
}
