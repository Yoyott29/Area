using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Slack;

public sealed record PostMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(SlackIds.ChannelPattern, ErrorMessage = SlackIds.ChannelMessage),
        Description("Identifiant du canal Slack où publier, par exemple C0123456789 : celui du « Copier le lien » du canal, le nom du canal n'est pas accepté")] string ChannelId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        MaxLength(3000, ErrorMessage = ValidationMessages.MaxLength),
        Description("Texte du message (3 000 caractères au plus)")] string Text,
    [property: RegularExpression(SlackIds.TimestampPattern, ErrorMessage = SlackIds.TimestampMessage),
        Description("Horodatage du message auquel répondre, par exemple 1700000000.000100 : le texte est publié dans son fil (facultatif)")] string? ThreadTs = null);

public sealed record PostMessageOutput(
    [property: Description("Identifiant du canal Slack où le message a été publié")] string ChannelId,
    [property: Description("Horodatage Slack du message publié")] string MessageTs,
    [property: Description("Lien permanent du message, absent quand Slack n'en renvoie pas")] string? Permalink);

public sealed class PostMessageReaction(IHttpClientFactory httpFactory) : Reaction<PostMessageParams, PostMessageOutput>
{
    private readonly SlackHttp slack = new(httpFactory);

    public override string Type => "slack.post_message";

    public override string Description => "Publie un message dans un canal Slack, ou en réponse dans un fil.";

    protected override async Task<PostMessageOutput> ExecuteAsync(PostMessageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var token = await SlackHttp.ResolveTokenAsync(ctx.Connection, ct);

        // Slack's post call takes no idempotency key, so a timeout after Slack accepted the message can post
        // it twice on retry. The engine's retry is still the better default than dropping it.
        // An empty string passes the pattern and means "not set".
        var threadTs = string.IsNullOrEmpty(parameters.ThreadTs) ? null : parameters.ThreadTs;
        var posted = await slack.PostMessageAsync(parameters.ChannelId, parameters.Text, threadTs, token, ct);

        // A threaded reply keeps the same channel. The channel Slack answers wins; the requested one stands in
        // when the answer omits it.
        return new PostMessageOutput(
            string.IsNullOrEmpty(posted.Channel) ? parameters.ChannelId : posted.Channel,
            posted.Ts!,
            string.IsNullOrEmpty(posted.Permalink) ? null : posted.Permalink);
    }
}
