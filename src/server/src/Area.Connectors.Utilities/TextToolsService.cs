using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class TextToolsService
{
    public static IServiceCollection AddTextToolsService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("text_tools", "Outils de texte", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#64748B",
            Icon = null,
            Description = "Transforme et analyse du texte : casse, nettoyage, extraction de liens, d'e-mails ou d'expressions régulières.",
        });
        services.AddNode<TransformReaction>();
        return services.AddNode<RegexExtractReaction>();
    }
}

public sealed record TransformParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        DataType(DataType.MultilineText), Description("Texte à transformer")] string Text,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        AllowedValues("upper", "lower", "trim", "slug", "length", "reverse", "strip_html", "extract_urls", "extract_emails"),
        Description("Opération à appliquer"), DefaultValue("trim")] string Operation);

public sealed record TransformOutput(
    [property: Description("Résultat de l'opération (une valeur par ligne pour les extractions)")] string Result,
    [property: Description("Nombre de caractères du résultat")] int Length);

public sealed class TransformReaction : Reaction<TransformParams, TransformOutput>
{
    public override string Type => "text_tools.transform";

    public override string Description => "Applique une transformation à un texte.";

    protected override Task<TransformOutput> ExecuteAsync(TransformParams p, ReactionContext ctx, CancellationToken ct)
    {
        var t = p.Text;
        var result = p.Operation switch
        {
            "upper" => t.ToUpperInvariant(),
            "lower" => t.ToLowerInvariant(),
            "trim" => t.Trim(),
            "slug" => Slug(t),
            "length" => t.Length.ToString(CultureInfo.InvariantCulture),
            "reverse" => string.Concat(new StringInfo(t).LengthInTextElements == 0 ? [] : TextElements(t).Reverse()),
            "strip_html" => WebUtility.HtmlDecode(Regex.Replace(t, "<[^>]*>", "", RegexOptions.None, TimeSpan.FromSeconds(1))).Trim(),
            "extract_urls" => Extract(t, @"https?://[^\s<>""')\]]+"),
            "extract_emails" => Extract(t, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}"),
            _ => throw new PermanentNodeException(ValidationCodes.NotAllowed, "Unknown operation."),
        };
        return Task.FromResult(new TransformOutput(result, result.Length));
    }

    private static IEnumerable<string> TextElements(string t)
    {
        var e = StringInfo.GetTextElementEnumerator(t);
        while (e.MoveNext()) yield return (string)e.Current;
    }

    private static string Extract(string t, string pattern) =>
        string.Join("\n", Regex.Matches(t, pattern, RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => m.Value).Distinct());

    private static string Slug(string t)
    {
        var sb = new StringBuilder();
        foreach (var c in t.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }
        return Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
    }
}

public sealed record RegexExtractParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        DataType(DataType.MultilineText), Description("Texte dans lequel chercher")] string Text,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Expression régulière (.NET)"), Display(Prompt = "commande #(\\d+)")] string Pattern);

public sealed record RegexExtractOutput(
    [property: Description("Première correspondance (vide si aucune)")] string Match,
    [property: Description("Groupes capturés de la première correspondance")] string[] Groups,
    [property: Description("Vrai si une correspondance a été trouvée")] bool Found);

public sealed class RegexExtractReaction : Reaction<RegexExtractParams, RegexExtractOutput>
{
    public override string Type => "text_tools.regex_extract";

    public override string Description => "Extrait la première correspondance d'une expression régulière.";

    protected override Task<RegexExtractOutput> ExecuteAsync(RegexExtractParams p, ReactionContext ctx, CancellationToken ct)
    {
        try
        {
            var m = Regex.Match(p.Text, p.Pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
            return Task.FromResult(m.Success
                ? new RegexExtractOutput(m.Value, m.Groups.Cast<Group>().Skip(1).Select(g => g.Value).ToArray(), true)
                : new RegexExtractOutput("", [], false));
        }
        catch (ArgumentException)
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The pattern is not a valid regular expression.");
        }
        catch (RegexMatchTimeoutException)
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The pattern took too long to evaluate.");
        }
    }
}
