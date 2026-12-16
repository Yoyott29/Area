using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class HttpService
{
    public static IServiceCollection AddHttpService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("http", "HTTP", AuthKind.None)
        {
            Category = ServiceCategories.Developer,
            Color = "#0EA5E9",
            Icon = null,
            Description = "Appelle n'importe quelle API web et surveille la disponibilité ou le contenu d'un site.",
        });
        services.AddNode<HttpRequestReaction>();
        services.AddNode<WebsiteDownTrigger>();
        services.AddNode<WebsiteUpTrigger>();
        services.AddNode<ContentChangedTrigger>();
        return services;
    }

    public const int MaxBody = 10 * 1024;

    /// <summary>Refuses URLs that point at the server's own network (loopback, private, link-local).</summary>
    public static async Task<Uri> CheckUrlAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The url must be an absolute http or https address.");
        }
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(uri.Host, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(uri.Host, ct);
        }
        catch (SocketException)
        {
            throw new TransientNodeException("The host name could not be resolved.");
        }
        if (addresses.Any(IsInternal))
        {
            throw new PermanentNodeException(ValidationCodes.NotAllowed, "Addresses on a private or local network are not allowed.");
        }
        return uri;
    }

    private static bool IsInternal(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
        {
            return true;
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return (ip.GetAddressBytes()[0] & 0xFE) == 0xFC;
        }
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 169 && b[1] == 254)
            || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    /// <summary>Reads at most <paramref name="limit"/> characters of the body.</summary>
    public static async Task<string> ReadBodyAsync(HttpResponseMessage response, int limit, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[limit];
        var read = 0;
        while (read < limit)
        {
            var n = await reader.ReadAsync(buffer.AsMemory(read, limit - read), ct);
            if (n == 0) break;
            read += n;
        }
        return new string(buffer, 0, read);
    }

    /// <summary>One GET for the website triggers. A network failure is a result, not an exception.</summary>
    public static async Task<(int Status, string Body, string Error)> ProbeAsync(HttpClient http, string url, CancellationToken ct, int bodyLimit = 0)
    {
        var uri = await CheckUrlAsync(url, ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(ConnectorHttp.UserAgent);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var body = bodyLimit > 0 ? await ReadBodyAsync(response, bodyLimit, ct) : "";
            var status = (int)response.StatusCode;
            return (status, body, status >= 400 ? $"HTTP {status}" : "");
        }
        catch (HttpRequestException e)
        {
            return (0, "", e.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (0, "", "Timeout");
        }
    }
}

public sealed record HttpRequestParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        AllowedValues("GET", "POST", "PUT", "PATCH", "DELETE"), Description("Méthode HTTP"), DefaultValue("GET")] string Method,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Adresse complète (http ou https)"), Display(Prompt = "https://api.example.com/items")] string Url,
    [property: DataType(DataType.MultilineText), Description("En-têtes, un par ligne au format « Nom: valeur »"),
        Display(Prompt = "Authorization: Bearer ...")] string? Headers = null,
    [property: DataType(DataType.MultilineText), Description("Corps de la requête (JSON ou texte)")] string? Body = null);

public sealed record HttpRequestOutput(
    [property: Description("Code de statut HTTP")] int Status,
    [property: Description("Vrai si le statut est 2xx")] bool Ok,
    [property: Description("Corps de la réponse (10 Ko maximum)")] string Body,
    [property: Description("Corps analysé quand c'est du JSON, sinon null")] object? Json);

public sealed class HttpRequestReaction(IHttpClientFactory httpClients) : Reaction<HttpRequestParams, HttpRequestOutput>
{
    public override string Type => "http.request";

    public override string Description => "Envoie une requête HTTP et récupère la réponse.";

    protected override async Task<HttpRequestOutput> ExecuteAsync(HttpRequestParams p, ReactionContext ctx, CancellationToken ct)
    {
        var uri = await HttpService.CheckUrlAsync(p.Url, ct);
        using var request = new HttpRequestMessage(new HttpMethod(p.Method.ToUpperInvariant()), uri);
        request.Headers.UserAgent.ParseAdd(ConnectorHttp.UserAgent);
        if (!string.IsNullOrEmpty(p.Body) && p.Method.ToUpperInvariant() != "GET")
        {
            var looksJson = p.Body.TrimStart().StartsWith('{') || p.Body.TrimStart().StartsWith('[');
            request.Content = new StringContent(p.Body, Encoding.UTF8, looksJson ? "application/json" : "text/plain");
        }
        foreach (var line in (p.Headers ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = line.IndexOf(':');
            if (i <= 0) continue;
            var name = line[..i].Trim();
            var value = line[(i + 1)..].Trim();
            if (!request.Headers.TryAddWithoutValidation(name, value))
            {
                request.Content ??= new StringContent("");
                request.Content.Headers.Remove(name);
                request.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        try
        {
            using var response = await httpClients.CreateClient(UtilitiesConnectors.HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var text = await HttpService.ReadBodyAsync(response, 1024 * 1024, ct);
            object? json = null;
            if (text.Length < 1024 * 1024)
            {
                try { json = JsonDocument.Parse(text).RootElement.Clone(); } catch (JsonException) { }
            }
            var status = (int)response.StatusCode;
            if (status >= 500)
            {
                throw new TransientNodeException($"The server answered HTTP {status}.");
            }
            return new HttpRequestOutput(status, response.IsSuccessStatusCode,
                text.Length > HttpService.MaxBody ? text[..HttpService.MaxBody] : text, json);
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"The server is unreachable: {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("The server did not answer in time.");
        }
    }
}

public sealed record WebsiteParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Adresse du site à surveiller"), Display(Prompt = "https://example.com")] string Url);

public sealed record WebsiteOutput(
    [property: Description("Adresse surveillée")] string Url,
    [property: Description("Code de statut HTTP (0 si le site est injoignable)")] int Status,
    [property: Description("Message d'erreur, vide si le site répond")] string Error,
    [property: Description("Heure de la vérification, au format ISO 8601")] string CheckedAt);

public abstract class WebsiteStateTrigger(IHttpClientFactory httpClients, TimeProvider clock, bool fireWhenDown)
    : Trigger<WebsiteParams, WebsiteOutput>
{
    protected override async Task<PollResult> PollAsync(WebsiteParams p, TriggerContext ctx, CancellationToken ct)
    {
        var (status, _, error) = await HttpService.ProbeAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), p.Url, ct);
        var down = error != "";
        var now = clock.GetUtcNow();
        var output = new WebsiteOutput(p.Url, status, error, now.ToString("O", CultureInfo.InvariantCulture));
        var wasDown = ctx.Cursor is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("down", out var d) && d.ValueKind == JsonValueKind.True;
        var transition = fireWhenDown ? down && !wasDown : !down && wasDown;
        var events = new List<TriggerEvent>();
        if (ctx.Manual)
        {
            events.Add(Event("manual:" + now.UtcTicks, output));
        }
        else if (transition)
        {
            events.Add(Event((fireWhenDown ? "down:" : "up:") + now.UtcTicks, output));
        }
        return new PollResult(events, Helpers.Cursor(new { down }));
    }
}

public sealed class WebsiteDownTrigger(IHttpClientFactory httpClients, TimeProvider clock) : WebsiteStateTrigger(httpClients, clock, true)
{
    public override string Type => "http.website_down";

    public override string Description => "Se déclenche quand un site passe de disponible à indisponible.";
}

public sealed class WebsiteUpTrigger(IHttpClientFactory httpClients, TimeProvider clock) : WebsiteStateTrigger(httpClients, clock, false)
{
    public override string Type => "http.website_up";

    public override string Description => "Se déclenche quand un site redevient disponible après une panne.";
}

public sealed record ContentChangedParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Adresse de la page à surveiller"), Display(Prompt = "https://example.com/prix")] string Url,
    [property: Description("Texte ou expression régulière à surveiller dans la page (toute la page si vide)"),
        Display(Prompt = "Prix : \\d+")] string? Pattern = null);

public sealed record ContentChangedOutput(
    [property: Description("Adresse surveillée")] string Url,
    [property: Description("Empreinte SHA-256 du contenu surveillé")] string Hash,
    [property: Description("Empreinte précédente (vide au premier relevé)")] string PreviousHash,
    [property: Description("Heure de la vérification, au format ISO 8601")] string CheckedAt);

public sealed class ContentChangedTrigger(IHttpClientFactory httpClients, TimeProvider clock)
    : Trigger<ContentChangedParams, ContentChangedOutput>
{
    public override string Type => "http.content_changed";

    public override string Description => "Se déclenche quand le contenu d'une page change.";

    protected override async Task<PollResult> PollAsync(ContentChangedParams p, TriggerContext ctx, CancellationToken ct)
    {
        var (status, body, error) = await HttpService.ProbeAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), p.Url, ct, 1024 * 1024);
        if (error != "")
        {
            throw new TransientNodeException($"The page could not be read ({error}).");
        }

        var watched = body;
        if (!string.IsNullOrEmpty(p.Pattern))
        {
            try
            {
                var matches = Regex.Matches(body, p.Pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
                watched = string.Join("\n", matches.Select(m => m.Value));
            }
            catch (ArgumentException)
            {
                watched = body.Contains(p.Pattern, StringComparison.Ordinal) ? p.Pattern : "";
            }
            catch (RegexMatchTimeoutException)
            {
                throw new PermanentNodeException(ValidationCodes.BadFormat, "The pattern took too long to evaluate.");
            }
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(watched))).ToLowerInvariant();
        var previous = ctx.Cursor is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("hash", out var h) ? h.GetString() ?? "" : "";
        var now = clock.GetUtcNow();
        var output = new ContentChangedOutput(p.Url, hash, previous, now.ToString("O", CultureInfo.InvariantCulture));
        var events = new List<TriggerEvent>();
        if (ctx.Manual)
        {
            events.Add(Event("manual:" + now.UtcTicks, output));
        }
        else if (previous != "" && previous != hash)
        {
            events.Add(Event("changed:" + now.UtcTicks, output));
        }
        return new PollResult(events, Helpers.Cursor(new { hash }));
    }
}
