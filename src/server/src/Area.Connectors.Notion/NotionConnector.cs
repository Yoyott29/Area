using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Notion;

public static class NotionConnector
{
    public const string HttpClientName = "notion";

    public static IServiceCollection AddNotionConnector(this IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName);

        // The connection comes from the OAuth layer, and Notion issues no refresh token and no expiry:
        // the stored token is used until Notion refuses it with a 401, and the user then has to sign in
        // again from the Services page. There is no deployment-wide token to fall back on.
        services.AddService(new ServiceInfo("notion", "Notion", AuthKind.OAuth2));
        services.AddNode<NewPageTrigger>();
        services.AddNode<CreatePageReaction>();
        return services;
    }
}

/// <summary>What a Notion page or database id looks like, as the parameters of both nodes accept it.</summary>
internal static class NotionIds
{
    // 32 hexadecimal digits, the dashes of the UUID form being optional (both are copied from Notion URLs).
    public const string Pattern = @"^[0-9a-f]{8}-?([0-9a-f]{4}-?){3}[0-9a-f]{12}$";

    public const string DatabaseMessage =
        "Le champ {0} doit être un identifiant de base de données Notion : 32 chiffres hexadécimaux, avec ou sans tirets.";

    public const string PageMessage =
        "Le champ {0} doit être un identifiant de page Notion : 32 chiffres hexadécimaux, avec ou sans tirets.";
}
