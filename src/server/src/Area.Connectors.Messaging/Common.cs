using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record SentOutput([property: Description("Statut de l'envoi")] string Status);

public sealed record SentIdOutput([property: Description("Identifiant du message côté service")] string MessageId);

internal static class Msg
{
    public static HttpClient Client(IHttpClientFactory factory) => factory.CreateClient(MessagingConnectors.HttpClientName);

    /// <summary>An http(s) URL entered by the user; the value is never echoed in the error (it may hold a token).</summary>
    public static Uri HttpUrl(string value, string what, bool httpsOnly = false)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && (httpsOnly || uri.Scheme != Uri.UriSchemeHttp)))
        {
            throw new PermanentNodeException("invalid_url", $"The {what} is not a valid {(httpsOnly ? "https" : "http(s)")} address.");
        }
        return uri;
    }

    /// <summary>Base address without trailing slash, for "{base}/path".</summary>
    public static string Base(string value, string what) => HttpUrl(value, what).ToString().TrimEnd('/');

    /// <summary>The stored webhook URL, else the optional parameter.</summary>
    public static async Task<Uri> WebhookAsync(string? fallback, ReactionContext ctx, CancellationToken ct)
    {
        string? url;
        try
        {
            url = await Credentials.ReadAsync(ctx.Connection, "webhook_url", ct);
        }
        catch (PermanentNodeException) when (!string.IsNullOrWhiteSpace(fallback))
        {
            url = fallback;
        }
        return HttpUrl(url ?? "", "webhook URL", httpsOnly: true);
    }

    public static async Task<HttpResponseMessage> PostFormAsync(HttpClient http, string url, IEnumerable<KeyValuePair<string, string>> form,
        Action<HttpRequestMessage> configure, string service, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        configure(request);
        return await ConnectorHttp.SendAsync(http, request, ct, service);
    }
}

public interface IWebhookParams
{
    string? WebhookUrl { get; }
}

/// <summary>Reaction that posts one JSON body to the user's incoming-webhook URL.</summary>
public abstract class WebhookReaction<TParams>(IHttpClientFactory httpClients) : Reaction<TParams, SentOutput>
    where TParams : class, IWebhookParams
{
    protected abstract string Service { get; }

    protected abstract object Body(TParams parameters);

    protected override async Task<SentOutput> ExecuteAsync(TParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var url = await Msg.WebhookAsync(parameters.WebhookUrl, ctx, ct);
        using var response = await ConnectorHttp.SendAsync(Msg.Client(httpClients),
            new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(Body(parameters), ConnectorHttp.WebJson),
                    System.Text.Encoding.UTF8, "application/json"),
            }, ct, Service);
        return new SentOutput("sent");
    }
}
