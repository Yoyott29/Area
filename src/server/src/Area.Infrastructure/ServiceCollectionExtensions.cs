using Area.Infrastructure.OAuth;
using Area.Infrastructure.Runs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Infrastructure;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// The one place the connection string is read from: ConnectionStrings:Database, whether
    /// it comes from appsettings, a .env file or the ConnectionStrings__Database environment
    /// variable that docker compose sets. The health endpoint and the compose file use the
    /// same spelling on purpose.
    /// </summary>
    public const string ConnectionStringKey = "Database";

    private const int MigrateAttempts = 15;

    /// <summary>
    /// Set this to false (as Database__MigrateAtStartup in the environment, or in appsettings) to
    /// start against a configured connection string without touching the schema. A connection
    /// string only names a database; it does not say who owns its schema. A test host describes a
    /// dependency it never intends to reach the same way an operator does, and only the person
    /// starting the process knows which of the two this is.
    /// </summary>
    public const string MigrateAtStartupKey = "Database:MigrateAtStartup";

    private static bool MigrateAtStartup(IConfiguration configuration) =>
        !bool.TryParse(configuration[MigrateAtStartupKey], out var value) || value;

    private static string? ConnectionString(IConfiguration configuration) =>
        configuration[$"ConnectionStrings:{ConnectionStringKey}"];

    public static bool HasAreaData(this IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(ConnectionString(configuration));

    /// <summary>Registers the database layer. Without a connection string the server still
    /// starts (OpenAPI, about.json and the tests need no database) and the data layer simply
    /// stays off, which /health reports as "not_configured" rather than guessing a host.</summary>
    public static IServiceCollection AddAreaData(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = ConnectionString(configuration);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return services;
        }

        services.AddSingleton(new AreaDataOptions(connectionString, MigrateAtStartup(configuration)));
        // Built now, not on first use: a missing key stops the start instead of the first OAuth callback.
        services.AddSingleton(TokenProtector.FromConfiguration(configuration));
        services.AddDbContext<AreaDb>(options => options.UseNpgsql(connectionString));
        services.AddScoped<ApiKeyConnections>();
        services.AddScoped<RunReadStore>();
        return services;
    }

    /// <summary>Says this service is connected with an API key the user pastes: PUT /connections/{serviceId}
    /// stores it and GET /connections lists the service. Has no effect on an OAuth2 service.</summary>
    public static IServiceCollection AddApiKeyService(this IServiceCollection services, string serviceId)
    {
        services.AddSingleton(new ApiKeyService(serviceId));
        return services;
    }

    /// <summary>
    /// Applies the EF Core migrations at startup, as the persistence page prescribes: the
    /// schema a running server has is the schema in Git, never one someone edited by hand.
    /// Retries because docker compose starts PostgreSQL and the server together and PostgreSQL
    /// needs a few seconds. Gives up loudly if the database never answers: an unreachable or
    /// half-migrated database must stop the process, not serve requests against an unknown schema.
    /// The retry is for availability only — two instances starting together both call MigrateAsync,
    /// which serialises on a PostgreSQL advisory lock, so one applies and the other finds it current.
    /// </summary>
    public static async Task<bool> ApplyAreaMigrationsAsync(
        this IServiceProvider services,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        if (scope.ServiceProvider.GetService<AreaDataOptions>() is not AreaDataOptions options)
        {
            logger.LogInformation("No database configured, skipping migrations.");
            return false;
        }
        if (!options.MigrateAtStartup)
        {
            logger.LogInformation("Skipping startup migrations: {Key} is false.", MigrateAtStartupKey);
            return false;
        }

        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync(cancellationToken);
                logger.LogInformation("Database schema is up to date.");
                return true;
            }
            catch (Exception exception) when (attempt < MigrateAttempts && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    "Database not ready ({Message}), retry {Attempt}/{Total}.",
                    exception.Message,
                    attempt,
                    MigrateAttempts);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }
}

/// <summary>
/// What the configuration said about the data layer, kept in one object so the rest of the process
/// asks dependency injection instead of reading appsettings a second time. MigrateAtStartup is true
/// unless someone said otherwise: the schema a running server has is the schema in Git.
/// </summary>
public sealed record AreaDataOptions(string ConnectionString, bool MigrateAtStartup);
