using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class DateTimeService
{
    public static IServiceCollection AddDateTimeService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("datetime", "Date et heure", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#0EA5E9",
            Icon = null,
            Description = "Donne la date et l'heure actuelles et calcule des dates, sans appel réseau.",
        });
        services.AddNode<NowReaction>();
        return services.AddNode<AddDurationReaction>();
    }

    public static string Format(DateTimeOffset value, string format)
    {
        try
        {
            return value.ToString(format, CultureInfo.GetCultureInfo("fr-FR"));
        }
        catch (FormatException)
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The format string is not a valid .NET date format.");
        }
    }
}

public sealed record NowParams(
    [property: Description("Fuseau horaire IANA (UTC si indisponible sur le serveur)"), DefaultValue("Europe/Paris")] string? Timezone = "Europe/Paris",
    [property: Description("Format de la date, par exemple dd/MM/yyyy HH:mm"), DefaultValue("dd/MM/yyyy HH:mm")] string? Format = "dd/MM/yyyy HH:mm");

public sealed record NowOutput(
    [property: Description("Date et heure au format ISO 8601")] string Iso,
    [property: Description("Date et heure au format demandé")] string Formatted,
    [property: Description("Jour de la semaine en anglais")] string Weekday,
    [property: Description("Horodatage Unix en secondes")] long Unix);

public sealed class NowReaction(TimeProvider clock) : Reaction<NowParams, NowOutput>
{
    public override string Type => "datetime.now";

    public override string Description => "Donne la date et l'heure actuelles.";

    protected override Task<NowOutput> ExecuteAsync(NowParams p, ReactionContext ctx, CancellationToken ct)
    {
        var utc = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(utc, Helpers.Zone(p.Timezone));
        return Task.FromResult(new NowOutput(
            local.ToString("O", CultureInfo.InvariantCulture),
            DateTimeService.Format(local, string.IsNullOrWhiteSpace(p.Format) ? "dd/MM/yyyy HH:mm" : p.Format),
            local.DayOfWeek.ToString().ToLowerInvariant(),
            utc.ToUnixTimeSeconds()));
    }
}

public sealed record AddDurationParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Date de départ au format ISO 8601"), Display(Prompt = "2026-12-25T09:00:00Z")] string Date,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(-5_256_000, 5_256_000, ErrorMessage = ValidationMessages.Range),
        Description("Minutes à ajouter (négatif pour reculer)")] int Minutes,
    [property: Description("Format de la date, par exemple dd/MM/yyyy HH:mm"), DefaultValue("dd/MM/yyyy HH:mm")] string? Format = "dd/MM/yyyy HH:mm");

public sealed record AddDurationOutput(
    [property: Description("Nouvelle date au format ISO 8601")] string Iso,
    [property: Description("Nouvelle date au format demandé")] string Formatted);

public sealed class AddDurationReaction : Reaction<AddDurationParams, AddDurationOutput>
{
    public override string Type => "datetime.add_duration";

    public override string Description => "Ajoute ou retire des minutes à une date.";

    protected override Task<AddDurationOutput> ExecuteAsync(AddDurationParams p, ReactionContext ctx, CancellationToken ct)
    {
        if (!DateTimeOffset.TryParse(p.Date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The date is not a valid ISO 8601 date-time.");
        }
        var result = date.AddMinutes(p.Minutes);
        return Task.FromResult(new AddDurationOutput(
            result.ToString("O", CultureInfo.InvariantCulture),
            DateTimeService.Format(result, string.IsNullOrWhiteSpace(p.Format) ? "dd/MM/yyyy HH:mm" : p.Format)));
    }
}
