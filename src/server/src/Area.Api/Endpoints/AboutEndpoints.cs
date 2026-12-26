using System.Net;
using Area.Core.Catalog;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Area.Api.Endpoints;

public static class AboutEndpoints
{
    public static IEndpointRouteBuilder MapAboutEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/about.json", GetAbout)
            .WithName("GetAbout")
            .WithTags("Catalog")
            .WithSummary("Services, actions and reactions offered by this server.")
            .WithDescription(
                "Returns the catalogue: every service with its actions (triggers) and reactions, each with the JSON Schema of its parameters and the values it publishes. "
                + "Nothing to send and no account needed; build the automation editor from this answer instead of hard-coding node types.")
            .WithoutBearer()
            .DocumentMethodNotAllowed();
        return app;
    }

    private static Ok<AboutDocument> GetAbout(HttpContext http, AboutCatalog catalog, TimeProvider clock) =>
        TypedResults.Ok(catalog.About(ClientHost(http.Connection.RemoteIpAddress), clock.GetUtcNow()));

    private static string? ClientHost(IPAddress? address) =>
        address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4().ToString() : address?.ToString();
}
