using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Infrastructure.OAuth;

public static class OAuthSetup
{
    /// <summary>Registers the OAuth2 connection services. Like the data layer it stays off without a
    /// database, and with no provider configured the flow simply answers "not connectable".</summary>
    public static IServiceCollection AddAreaOAuth(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.HasAreaData())
        {
            return services;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(OAuthProviders.FromConfiguration(configuration));
        services.AddSingleton(LoginProviders.FromConfiguration(configuration));
        // One long-lived client; the connection lifetime keeps it honest about DNS changes.
        services.TryAddSingleton(_ => new OAuthTokenClient(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
        {
            Timeout = TimeSpan.FromSeconds(15),
        }));
        services.AddScoped<OAuthFlow>();
        services.AddScoped<LoginFlow>();
        services.AddScoped<ConnectionTokens>();
        services.AddScoped<ConnectionStatuses>();
        services.AddScoped<ConnectionRemovals>();
        return services;
    }
}
