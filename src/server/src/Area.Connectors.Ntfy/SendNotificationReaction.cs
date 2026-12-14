using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Ntfy;

public sealed record SendNotificationParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Sujet ntfy sur lequel publier : tous les appareils abonnés reçoivent la notification")] string Topic,
    [property: Description("Titre de la notification ; accepte les {{ references }}")] string? Title,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte de la notification ; accepte les {{ references }}")] string Message);

public sealed record SendNotificationOutput(
    [property: Description("Identifiant donné par ntfy à la notification ; vide si ntfy n'en a pas renvoyé")] string MessageId);

public sealed class SendNotificationReaction([FromKeyedServices(NtfyConnector.HttpClientKey)] HttpClient http)
    : Reaction<SendNotificationParams, SendNotificationOutput>
{
    /// <summary>
    /// Measured on ntfy.sh: 4095 bytes stay a text notification, 4096 and more become an
    /// "attachment.txt" and the phone shows "You received a file" instead of the text.
    /// </summary>
    public const int MaxMessageBytes = 4095;

    public override string Type => "ntfy.send_notification";

    public override string Description => "Envoie une notification push à tous les appareils abonnés à un sujet ntfy.";

    protected override async Task<SendNotificationOutput> ExecuteAsync(
        SendNotificationParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        if (parameters.Topic is "." or "..")
        {
            // A dot segment would be resolved by the URL parser and leave the topic path.
            throw new PermanentNodeException("invalid_topic", "The topic cannot be '.' or '..'.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Uri.EscapeDataString(parameters.Topic))
        {
            Content = new StringContent(Truncate(parameters.Message), Encoding.UTF8, "text/plain"),
        };
        if (!string.IsNullOrEmpty(parameters.Title))
        {
            request.Headers.TryAddWithoutValidation("Title", EncodeHeader(parameters.Title));
        }

        // ntfy ignores X-Dedup-Id (measured: two posts sharing one id both reach the topic). What it
        // honours is X-Sequence-ID: a post with a sequence id already used on the topic replaces the
        // earlier notification on subscribers' devices instead of adding a second one. That protects
        // the retry where the first post arrived but its answer was lost; the topic history still
        // lists both messages, and a subscriber that ignores sequence ids shows both.
        request.Headers.TryAddWithoutValidation("X-Sequence-ID", SequenceId(ctx.IdempotencyKey));

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response);
            }
            return new SendNotificationOutput(await ReadMessageId(response, ct));
        }
        catch (HttpRequestException)
        {
            throw new TransientNodeException("ntfy could not be reached.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("ntfy did not answer in time.");
        }
    }

    /// <summary>
    /// Status to exception. Neither the topic nor the answer body is repeated: both end up in run logs.
    /// 408 and 429 are the 4xx that a later attempt can fix; the other 4xx are not.
    /// </summary>
    private static Exception Failure(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        if (status is 408 or 429 or >= 500)
        {
            return new TransientNodeException($"ntfy answered {status}.", response.Headers.RetryAfter?.Delta);
        }
        return new PermanentNodeException("notification_rejected", $"ntfy refused the notification ({status}).");
    }

    private static async Task<string> ReadMessageId(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return body.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()!
                : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    /// <summary>ntfy accepts [A-Za-z0-9_-] and 64 characters at most; the engine key is "runId:nodeId".</summary>
    private static string SequenceId(string idempotencyKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)));

    /// <summary>RFC 2047 encoded word: headers are ASCII only, and base64 leaves no room for a line break.</summary>
    private static string EncodeHeader(string text) =>
        $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}?=";

    private static string Truncate(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= MaxMessageBytes)
        {
            return text;
        }
        // Step back while the first dropped byte is a continuation byte: never cut a character in two.
        var cut = MaxMessageBytes;
        while (cut > 0 && (bytes[cut] & 0xC0) == 0x80)
        {
            cut--;
        }
        return Encoding.UTF8.GetString(bytes, 0, cut);
    }
}
