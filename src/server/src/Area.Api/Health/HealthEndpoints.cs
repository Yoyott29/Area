using System.Text.Json;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

public static class HealthEndpoints
{
    // The probes run side by side, so this is also the longest /health waits: one second is the
    // promise, and a probe that does not answer by then is reported down instead of holding the rest.
    private static readonly TimeSpan Ceiling = TimeSpan.FromMilliseconds(800);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IServiceCollection AddAreaHealth(this IServiceCollection services)
    {
        services.AddSingleton<OidcHealthCheck>();
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(HealthOpenApi.Database, timeout: Ceiling)
            .AddCheck<OidcHealthCheck>(HealthOpenApi.Oidc, HealthStatus.Degraded, timeout: Ceiling)
            .AddCheck<SchedulerHealthCheck>(HealthOpenApi.Scheduler, timeout: Ceiling);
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

    /// <summary>
    /// Completes the operation AddHealthDocument writes by hand, which no route transformer sees: no bearer
    /// token, and the 405 of the other methods. Call it after AddHealthDocument.
    /// </summary>
    public static OpenApiOptions AddHealthAccessDocument(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            var operation = document.Paths["/health"].Operations![HttpMethod.Get];
            operation.Security ??= [];
            operation.Responses!["405"] = PublicRoutes.MethodNotAllowed();
            return Task.CompletedTask;
        });
        return options;
    }

    private static Task WriteAsync(HttpContext http, HealthReport report)
    {
        // The body lists exactly the dependencies the document names. A probe registered under
        // another name is caught by a test, it never disappears from the answer unnoticed.
        var dependencies = HealthOpenApi.DependencyNames.ToDictionary(name => name, name => Dependency(report, name));
        return http.Response.WriteAsJsonAsync(new HealthDocument(ReportStatus(report.Status), Milliseconds(report.TotalDuration), dependencies), Json);
    }

    private static DependencyDocument Dependency(HealthReport report, string name) =>
        new(DependencyStatus(report, name), report.Entries.TryGetValue(name, out var entry) ? Milliseconds(entry.Duration) : 0);

    private static long Milliseconds(TimeSpan duration) => (long)Math.Round(duration.TotalMilliseconds);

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

    private sealed record DependencyDocument(string Status, long DurationMs);

    private sealed record HealthDocument(string Status, long DurationMs, Dictionary<string, DependencyDocument> Dependencies);
}
