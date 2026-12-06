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

        services.AddDbContext<AreaDb>(options => options.UseNpgsql(connectionString));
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
        var db = scope.ServiceProvider.GetService<AreaDb>();
        if (db is null)
        {
            logger.LogInformation("No database configured, skipping migrations.");
            return false;
        }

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
