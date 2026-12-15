using Area.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

// Opens a real connection through the registered AreaDb and runs "select 1" with a short budget.
// No connection string means no dependency to check (not_configured); a database that refuses,
// fails or stays silent past the budget is down, which the writer turns into a 503. The probe never
// throws, so /health keeps answering while PostgreSQL is away. Registered under HealthOpenApi.Database.
public sealed class DatabaseHealthCheck(IConfiguration configuration, IServiceProvider services) : IHealthCheck
{
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(700);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Database")))
        {
            return HealthCheckResult.Healthy(HealthOpenApi.NotConfigured);
        }

        // A connection string without a context means the data layer was taken out: nothing answers.
        if (services.GetService<AreaDb>() is not AreaDb db)
        {
            return HealthCheckResult.Unhealthy(HealthOpenApi.Down);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Budget);
        try
        {
            var connection = db.Database.GetDbConnection();
            await connection.OpenAsync(timeout.Token);
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "select 1";
                await command.ExecuteScalarAsync(timeout.Token);
            }
            finally
            {
                await connection.CloseAsync();
            }
            return HealthCheckResult.Healthy(HealthOpenApi.Up);
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy(HealthOpenApi.Down, exception);
        }
    }
}
