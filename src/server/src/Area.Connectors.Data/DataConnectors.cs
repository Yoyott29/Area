using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Data;

public static class DataConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "data";

    public static IServiceCollection AddDataConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<GeoLocator>();

        Service(services, "weather", "Météo", ServiceCategories.Data, "#0EA5E9", null,
            "Météo actuelle et prévisions (Open-Meteo), sans clé.");
        services.AddNode<TemperatureAboveTrigger>().AddNode<TemperatureBelowTrigger>().AddNode<RainTomorrowTrigger>().AddNode<GetCurrentWeatherReaction>();

        Service(services, "air_quality", "Qualité de l'air", ServiceCategories.Data, "#22C55E", null,
            "Indice européen de qualité de l'air (Open-Meteo), sans clé.");
        services.AddNode<AqiAboveTrigger>().AddNode<GetAirQualityReaction>();

        Service(services, "crypto", "Cryptomonnaies", ServiceCategories.Finance, "#F7931A", "bitcoin",
            "Prix et variations des cryptomonnaies (CoinGecko), sans clé.");
        services.AddNode<PriceAboveTrigger>().AddNode<PriceBelowTrigger>().AddNode<Change24hAboveTrigger>().AddNode<GetPriceReaction>();

        Service(services, "currency", "Taux de change", ServiceCategories.Finance, "#2563EB", null,
            "Taux de change et conversion de devises (Frankfurter, taux de la BCE), sans clé.");
        services.AddNode<RateAboveTrigger>().AddNode<RateBelowTrigger>().AddNode<ConvertReaction>();

        Service(services, "earthquake", "Séismes", ServiceCategories.Data, "#DC2626", null,
            "Séismes récents dans le monde (USGS), sans clé.");
        services.AddNode<NewEarthquakeTrigger>();

        Service(services, "nasa", "NASA", ServiceCategories.Media, "#0B3D91", "nasa",
            "Image astronomique du jour de la NASA (clé NASA_API_KEY optionnelle, DEMO_KEY par défaut).");
        services.AddNode<NewPictureOfTheDayTrigger>().AddNode<GetPictureOfTheDayReaction>();

        Service(services, "iss", "Station spatiale (ISS)", ServiceCategories.Data, "#1D4ED8", null,
            "Position en direct de la Station spatiale internationale, sans clé.");
        services.AddNode<IssOverheadTrigger>().AddNode<GetIssPositionReaction>();

        Service(services, "sun", "Soleil", ServiceCategories.Time, "#F59E0B", null,
            "Lever et coucher du soleil d'un lieu (sunrise-sunset.org), sans clé.");
        services.AddNode<SunriseTrigger>().AddNode<SunsetTrigger>();

        Service(services, "holidays", "Jours fériés", ServiceCategories.Time, "#7C3AED", null,
            "Jours fériés officiels par pays (Nager.Date), sans clé.");
        services.AddNode<PublicHolidayTodayTrigger>().AddNode<NextHolidayReaction>();

        Service(services, "steam", "Steam", ServiceCategories.Media, "#1B2838", "steam",
            "Actualités et promotions des jeux Steam, sans clé.");
        services.AddNode<SteamNewNewsTrigger>().AddNode<SteamPriceDropTrigger>().AddNode<GetGameReaction>();

        Service(services, "f1", "Formule 1", ServiceCategories.Media, "#E10600", "f1",
            "Résultats et calendrier de la Formule 1 (Jolpica), sans clé.");
        services.AddNode<NewRaceResultTrigger>().AddNode<NextRaceReaction>();

        Service(services, "country", "Pays", ServiceCategories.Data, "#0D9488", null,
            "Informations sur les pays (Banque mondiale), sans clé.");
        services.AddNode<GetCountryReaction>();

        Service(services, "space_launches", "Lancements spatiaux", ServiceCategories.Media, "#6366F1", null,
            "Prochains lancements de fusées dans le monde (The Space Devs), sans clé.");
        services.AddNode<LaunchSoonTrigger>();

        return services;
    }

    static void Service(IServiceCollection s, string id, string name, string category, string color, string? icon, string description) =>
        s.AddService(new ServiceInfo(id, name, AuthKind.None) { Category = category, Color = color, Icon = icon, Description = description });
}
