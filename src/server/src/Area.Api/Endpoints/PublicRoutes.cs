using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

// What the document says of the routes that need no token. Documentation only: nothing here changes an answer.
public static class PublicRoutes
{
    /// <summary>
    /// Writes "security": [] for a public route, so a client reads "no token" instead of guessing it from a
    /// missing key. It never removes a requirement: a route that also has RequireAuthorization() keeps its lock.
    /// </summary>
    public static RouteHandlerBuilder WithoutBearer(this RouteHandlerBuilder route) =>
        route.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Security ??= [];
            return Task.CompletedTask;
        });

    /// <summary>Documents the 405 of a path that only serves GET, the one 4xx such a path can answer.</summary>
    public static RouteHandlerBuilder DocumentMethodNotAllowed(this RouteHandlerBuilder route) =>
        route.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Responses ??= [];
            operation.Responses["405"] = MethodNotAllowed();
            return Task.CompletedTask;
        });

    /// <summary>The routing's own answer to another method: an Allow header and no body.</summary>
    public static OpenApiResponse MethodNotAllowed() => new()
    {
        Description = "The path was called with another method: only GET is served. The body is empty.",
        Headers = new Dictionary<string, IOpenApiHeader>
        {
            ["Allow"] = new OpenApiHeader
            {
                Description = "The method the path serves: GET.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            },
        },
    };
}
