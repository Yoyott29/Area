using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class ShortenerService
{
    public static IServiceCollection AddShortenerService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("shortener", "Raccourcisseur d'URL", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#14B8A6",
            Icon = null,
            Description = "Raccourcit une adresse web (is.gd).",
        });
        return services.AddNode<ShortenUrlReaction>();
    }
}

public sealed record ShortenUrlParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Adresse à raccourcir"), Display(Prompt = "https://example.com/une/longue/adresse")] string Url);

public sealed record ShortenUrlOutput(
    [property: Description("Adresse raccourcie")] string ShortUrl);

public sealed class ShortenUrlReaction(IHttpClientFactory httpClients) : Reaction<ShortenUrlParams, ShortenUrlOutput>
{
    public override string Type => "shortener.shorten_url";

    public override string Description => "Raccourcit une adresse web.";

    protected override async Task<ShortenUrlOutput> ExecuteAsync(ShortenUrlParams p, ReactionContext ctx, CancellationToken ct)
    {
        if (!Uri.TryCreate(p.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The url must be an absolute http or https address.");
        }
        var json = await ConnectorHttp.GetJsonAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName),
            $"https://is.gd/create.php?format=json&url={Uri.EscapeDataString(p.Url)}", ct, service: "is.gd");
        var shortUrl = json.Str("shorturl");
        if (shortUrl == "")
        {
            throw new PermanentNodeException("shortening_failed", $"is.gd refused the address: {json.Str("errormessage")}");
        }
        return new ShortenUrlOutput(shortUrl);
    }
}
