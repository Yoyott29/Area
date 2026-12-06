using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

public static class HealthEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IServiceCollection AddAreaHealth(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(HealthOpenApi.Database);
        return services;
    }

    public static IEndpointRouteBuilder MapAreaHealth(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteAsync })
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Get]))
            .WithName(HealthOpenApi.OperationId)
            .WithTags(HealthOpenApi.Tag)
            .WithSummary(HealthOpenApi.Summary);
        return app;
    }

    private static Task WriteAsync(HttpContext http, HealthReport report)
    {
        // The body lists exactly the dependencies the document names. A probe registered under
        // another name is caught by a test, it never disappears from the answer unnoticed.
        var dependencies = HealthOpenApi.DependencyNames.ToDictionary(name => name, name => DependencyStatus(report, name));
        return http.Response.WriteAsJsonAsync(new HealthDocument(ReportStatus(report.Status), dependencies), Json);
    }

    // A healthy probe may name its own state (not_configured, pending). Any other state wins
    // over the description, so a probe cannot write itself healthy-looking while reporting down.
    private static string DependencyStatus(HealthReport report, string name) =>
        report.Entries.TryGetValue(name, out var entry)
            ? entry.Status switch
            {
                HealthStatus.Healthy => entry.Description switch
                {
                    HealthOpenApi.NotConfigured => HealthOpenApi.NotConfigured,
                    HealthOpenApi.Pending => HealthOpenApi.Pending,
                    _ => HealthOpenApi.Up,
                },
                HealthStatus.Degraded => HealthOpenApi.Degraded,
                _ => HealthOpenApi.Down,
            }
            : HealthOpenApi.NotConfigured;

    private static string ReportStatus(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => HealthOpenApi.Healthy,
        HealthStatus.Degraded => HealthOpenApi.Degraded,
        _ => HealthOpenApi.Unhealthy,
    };

    private sealed record HealthDocument(string Status, Dictionary<string, string> Dependencies);
}
