namespace Area.Api;

// CORS: which web addresses may call the API from a browser.
public static class Cors
{
    // Comma-separated list, env var Cors__AllowedOrigins.
    public const string AllowedOriginsKey = "Cors:AllowedOrigins";

    public static IServiceCollection AddAreaCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = (configuration[AllowedOriginsKey] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Location is exposed so the browser can read where a created item lives, Retry-After so it can read
        // how long to wait after a 429 from the sign-in endpoints.
        services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Location", "Retry-After")));
        return services;
    }
}
