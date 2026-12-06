using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

// No database provider is wired yet: this probe never reports a failure.
// Persistence (F3) replaces the body below and keeps two things: register the probe under
// HealthOpenApi.Database (a test fails if a probe appears under another name), and keep the
// words defined by the contract.
public sealed class DatabaseHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(string.IsNullOrWhiteSpace(configuration.GetConnectionString("Database"))
            ? HealthCheckResult.Healthy(HealthOpenApi.NotConfigured)
            : HealthCheckResult.Healthy(HealthOpenApi.Pending));
}
