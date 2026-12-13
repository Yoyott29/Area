using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using Area.Abstractions;

namespace Area.Connectors.Discord;

public sealed record SendWebhookMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(2000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Description("Texte du message, de 1 à 2000 caractères")] string Content,
    [property: Description("Webhook Discord vers lequel publier, utilisé quand l'automatisation n'a pas de connexion enregistrée")] string? WebhookUrl = null);

public sealed record SendWebhookMessageOutput(
    [property: Description("Texte qui a été envoyé")] string Content);

/// <summary>Posts a message to a Discord channel through the user's webhook.</summary>
public sealed class SendWebhookMessageReaction(IHttpClientFactory httpClients)
    : Reaction<SendWebhookMessageParams, SendWebhookMessageOutput>
{
    public override string Type => "discord.send_webhook_message";

    public override string Description => "Envoie un message dans un canal Discord par un webhook.";

    protected override async Task<SendWebhookMessageOutput> ExecuteAsync(
        SendWebhookMessageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var webhookUrl = await ResolveWebhookAsync(parameters, ctx, ct);
        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new PermanentNodeException("invalid_webhook", "The Discord webhook URL is not a valid https address.");
        }

        // Discord has no idempotency header, whichever webhook is used: when the engine retries a step whose first attempt
        // reached Discord but lost the answer, the message appears twice. The key is therefore
        // never sent; it only goes into the error messages so that a failed step can be traced.
        var body = new { content = parameters.Content };
        try
        {
            using var response = await httpClients.CreateClient(DiscordConnector.HttpClientName).PostAsJsonAsync(uri, body, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response, ctx.IdempotencyKey);
            }
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"Discord is unreachable: {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("Discord did not answer in time.");
        }

        // A 2xx answer carries an empty body: what was sent is the only thing worth recording.
        return new SendWebhookMessageOutput(parameters.Content);
    }

    /// <summary>
    /// Prefers the webhook stored with the user's connection; the parameter only covers areas
    /// that have no connection yet. Neither value may appear in an error, the URL holds a token.
    /// </summary>
    private static async Task<string?> ResolveWebhookAsync(
        SendWebhookMessageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        try
        {
            return await ctx.Connection.GetAccessTokenAsync(ct);
        }
        catch (PermanentNodeException)
        {
            return parameters.WebhookUrl;
        }
    }

    private static Exception Failure(HttpResponseMessage response, string step)
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return new TransientNodeException($"Discord rate limit (HTTP 429, step {step}).", response.Headers.RetryAfter?.Delta);
        }

        return status >= 500
            ? new TransientNodeException($"Discord answered HTTP {status} (step {step}).")
            : new PermanentNodeException("webhook_rejected", $"Discord refused the message (HTTP {status}): bad webhook or payload.");
    }
}
