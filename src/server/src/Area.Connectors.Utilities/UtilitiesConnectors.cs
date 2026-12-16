using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Utilities;

public static class UtilitiesConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "utilities";

    public static IServiceCollection AddUtilitiesConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.TryAddSingleton(TimeProvider.System);
        return services
            .AddHttpService()
            .AddTranslateService()
            .AddShortenerService()
            .AddQrCodeService()
            .AddJokesService()
            .AddQuotesService()
            .AddAnimalsService()
            .AddDateTimeService()
            .AddTextToolsService()
            .AddRandomService()
            .AddMathService();
    }
}

internal static class Helpers
{
    public static TimeZoneInfo Zone(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "Europe/Paris" : id);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static string Today(TimeProvider clock) =>
        TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone(null)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static System.Text.Json.JsonElement? Cursor(object value) =>
        System.Text.Json.JsonSerializer.SerializeToElement(value);
}

public sealed record NoParams;
