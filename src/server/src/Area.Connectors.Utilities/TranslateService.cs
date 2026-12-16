using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class TranslateService
{
    public static IServiceCollection AddTranslateService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("translate", "Traduction", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#4285F4",
            Icon = null,
            Description = "Traduit un texte d'une langue à une autre (MyMemory).",
        });
        return services.AddNode<TranslateTextReaction>();
    }
}

public sealed record TranslateTextParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(500, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        DataType(DataType.MultilineText), Description("Texte à traduire (500 caractères maximum)")] string Text,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z]{2,3}(-[A-Za-z]{2})?$", ErrorMessage = "Le champ {0} doit être un code de langue, par exemple en ou fr."),
        Description("Code de la langue cible"), DefaultValue("en"), Display(Prompt = "en")] string Target,
    [property: RegularExpression(@"^(auto|[A-Za-z]{2,3}(-[A-Za-z]{2})?)$", ErrorMessage = "Le champ {0} doit être auto ou un code de langue."),
        Description("Code de la langue du texte, auto pour la détecter"), DefaultValue("auto")] string? Source = "auto");

public sealed record TranslateTextOutput(
    [property: Description("Texte traduit")] string TranslatedText);

public sealed class TranslateTextReaction(IHttpClientFactory httpClients) : Reaction<TranslateTextParams, TranslateTextOutput>
{
    public override string Type => "translate.translate_text";

    public override string Description => "Traduit un texte dans la langue choisie.";

    protected override async Task<TranslateTextOutput> ExecuteAsync(TranslateTextParams p, ReactionContext ctx, CancellationToken ct)
    {
        var source = string.IsNullOrWhiteSpace(p.Source) || p.Source.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "Autodetect" : p.Source;
        var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(p.Text)}&langpair={Uri.EscapeDataString(source + "|" + p.Target)}";
        var json = await ConnectorHttp.GetJsonAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), url, ct, service: "MyMemory");
        if (json.TryGetProperty("responseData", out var data) && data.ValueKind == System.Text.Json.JsonValueKind.Object
            && data.Str("translatedText") is { Length: > 0 } text && json.Num("responseStatus") == 200)
        {
            return new TranslateTextOutput(text);
        }
        throw new PermanentNodeException("translation_failed", $"MyMemory could not translate the text: {json.Str("responseDetails")}");
    }
}
