using System.Net;
using System.Text;

namespace Area.DemoIdp;

/// <summary>
/// The one HTML page of the provider: plain markup and inline CSS, no framework and no outside request.
/// The text is French on purpose, a person reads it during the demo. Every value is HTML-encoded.
/// </summary>
internal static class ConsentPage
{
    public static string Render(DemoIdpOptions options, PendingAuthorization request, string state)
    {
        var scopes = request.Scope.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"fr\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>Autorisation - fournisseur de démonstration</title>\n<style>\n")
            .Append("body{font-family:system-ui,sans-serif;background:#f3f4f6;margin:0;display:grid;")
            .Append("min-height:100vh;place-items:center}\n")
            .Append("main{background:#fff;border-radius:8px;box-shadow:0 1px 4px #0003;padding:2rem;")
            .Append("max-width:26rem}\n")
            .Append("button{font-size:1rem;padding:.6rem 1.2rem;margin-right:.6rem;border:0;border-radius:6px;")
            .Append("cursor:pointer}\n")
            .Append("button[value=approve]{background:#2563eb;color:#fff}\n")
            .Append("button[value=deny]{background:#e5e7eb}\n")
            .Append("</style>\n</head>\n<body>\n<main>\n")
            .Append("<h1>Autoriser l'accès ?</h1>\n")
            .Append("<p><strong>").Append(Encode(DemoIdpOptions.ApplicationName)).Append("</strong>")
            .Append(" demande l'accès au compte de démonstration <strong>").Append(Encode(options.AccountEmail))
            .Append("</strong> (").Append(Encode(options.AccountName)).Append(").</p>\n");

        if (scopes.Length == 0)
        {
            html.Append("<p>Aucun droit particulier n'est demandé.</p>\n");
        }
        else
        {
            html.Append("<p>Droits demandés :</p>\n<ul>\n");
            foreach (var scope in scopes)
            {
                html.Append("<li>").Append(Encode(scope)).Append("</li>\n");
            }
            html.Append("</ul>\n");
        }

        html.Append("<form method=\"post\" action=\"/authorize/consent\">\n");
        Hidden(html, "client_id", request.ClientId);
        Hidden(html, "state", state);
        Hidden(html, "redirect_uri", request.RedirectUri);
        Hidden(html, "code_challenge", request.CodeChallenge);
        Hidden(html, "code_challenge_method", "S256");
        html.Append("<button type=\"submit\" name=\"decision\" value=\"approve\">Autoriser</button>\n")
            .Append("<button type=\"submit\" name=\"decision\" value=\"deny\">Refuser</button>\n")
            .Append("</form>\n</main>\n</body>\n</html>\n");
        return html.ToString();
    }

    private static void Hidden(StringBuilder html, string name, string value) =>
        html.Append("<input type=\"hidden\" name=\"").Append(name).Append("\" value=\"")
            .Append(Encode(value)).Append("\">\n");

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
