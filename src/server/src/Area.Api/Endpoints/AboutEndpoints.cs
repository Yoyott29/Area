using System.Net;
using Area.Core.Catalog;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Area.Api.Endpoints;

public static class AboutEndpoints
{
    public static IEndpointRouteBuilder MapAboutEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/about.json", GetAbout)
            .WithName("GetAbout")
            .WithTags("Catalog")
            .WithSummary("Services, actions and reactions offered by this server.");
        return app;
    }

    private static Ok<AboutDocument> GetAbout(HttpContext http, AboutCatalog catalog, TimeProvider clock)
    {
        // Absent from DI when there is no database configuration.
        var providers = http.RequestServices.GetService<OAuthProviders>();
        return TypedResults.Ok(catalog.About(
            ClientHost(http.Connection.RemoteIpAddress), clock.GetUtcNow(),
            providers is null ? null : id => providers.ForService(id) is not null));
    }

    private static string? ClientHost(IPAddress? address) =>
        address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4().ToString() : address?.ToString();
}
