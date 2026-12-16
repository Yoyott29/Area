using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

// ---- Reddit ----

public sealed record RedditNewPostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9_]{2,21}$", ErrorMessage = "Le champ {0} doit être un nom de subreddit sans le préfixe r/, par exemple programming."),
        Display(Prompt = "programming"),
        Description("Nom du subreddit, sans le préfixe r/")] string Subreddit,
    [property: StringLength(100, ErrorMessage = ValidationMessages.MaxLength),
        Display(Prompt = "rust"),
        Description("Mot-clé facultatif : seuls les posts dont le titre ou le texte le contient déclenchent")] string? Keyword = null);

public sealed record RedditNewPostOutput(
    [property: Description("Identifiant du post")] string Id,
    [property: Description("Titre du post")] string Title,
    [property: Description("Adresse du post sur Reddit")] string Url,
    [property: Description("Auteur du post")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Texte du post, sans balises")] string Summary,
    [property: Description("Adresse du lien partagé (identique au post pour un post texte)")] string LinkUrl,
    [property: Description("Score du post (0 si inconnu)")] int Score);

public sealed class RedditNewPostTrigger(IHttpClientFactory httpClients) : Trigger<RedditNewPostParams, RedditNewPostOutput>
{
    public override string Type => "reddit.new_post";
    public override string Description => "Se déclenche quand un nouveau post est publié dans un subreddit.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(RedditNewPostParams p, TriggerContext ctx, CancellationToken ct)
    {
        var http = Feed.Client(httpClients);
        List<RedditNewPostOutput> posts;
        try
        {
            var json = await ConnectorHttp.GetJsonAsync(http, $"https://www.reddit.com/r/{p.Subreddit}/new.json?limit=10", ct, null, "Reddit");
            posts = Feed.Arr(Feed.Obj(json, "data"), "children").Select(c => c.TryGetProperty("data", out var d) ? d : c).Select(d =>
            {
                var permalink = "https://www.reddit.com" + d.Str("permalink");
                var link = d.Str("url");
                return new RedditNewPostOutput(d.Str("name"), WebNames(d.Str("title")), permalink, d.Str("author"),
                    Feed.Unix(d.Num("created_utc")), Feed.Clean(d.Str("selftext")), link != "" ? link : permalink, (int)d.Num("score"));
            }).ToList();
        }
        catch (Exception e) when (e is TransientNodeException or PermanentNodeException { Code: "access_denied" or "not_found" })
        {
            // Reddit often blocks anonymous JSON from server addresses: the RSS feed is more tolerant.
            var xml = await ConnectorHttp.GetStringAsync(http, $"https://www.reddit.com/r/{p.Subreddit}/new/.rss?limit=10", ct, null, "Reddit");
            posts = Feed.Parse(xml).Select(x => new RedditNewPostOutput(x.Id, x.Title, x.Url, x.Author.TrimStart('/').Replace("u/", ""),
                x.PublishedAt, x.Summary, x.Url, 0)).ToList();
        }
        return Feed.Result(posts.Where(x => Feed.Contains(p.Keyword, x.Title, x.Summary)).Select(x => Event("reddit:" + x.Id, x)));
    }

    private static string WebNames(string title) => Feed.Clean(title, 500);
}

// ---- Bluesky ----

internal static class BlueskyApi
{
    public const string Pds = "https://bsky.social/xrpc/";
}

public sealed record BlueskyNewPostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9.:_-]+$", ErrorMessage = "Le champ {0} doit être un identifiant Bluesky, par exemple bsky.app."),
        Display(Prompt = "bsky.app"),
        Description("Identifiant (handle) du compte à suivre, sans @")] string Actor);

public sealed record BlueskyNewPostOutput(
    [property: Description("Texte du post")] string Text,
    [property: Description("Adresse du post sur bsky.app")] string Url,
    [property: Description("Identifiant (handle) de l'auteur")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Identifiant technique (URI) du post")] string Uri,
    [property: Description("Nombre de likes")] int Likes);

public sealed class BlueskyNewPostTrigger(IHttpClientFactory httpClients) : Trigger<BlueskyNewPostParams, BlueskyNewPostOutput>
{
    public override string Type => "bluesky.new_post";
    public override string Description => "Se déclenche quand un compte Bluesky publie un nouveau post.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(BlueskyNewPostParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            "https://public.api.bsky.app/xrpc/app.bsky.feed.getAuthorFeed?filter=posts_no_replies&limit=10&actor=" + Uri.EscapeDataString(p.Actor),
            ct, null, "Bluesky");
        return Feed.Result(Feed.Arr(json, "feed")
            .Where(f => !f.TryGetProperty("reason", out var reason) || reason.ValueKind == JsonValueKind.Null) // skip reposts
            .Select(f => Feed.Obj(f, "post"))
            .Where(post => post.Str("uri") != "")
            .Select(post =>
            {
                var uri = post.Str("uri");
                var handle = Feed.Obj(post, "author").Str("handle");
                var record = Feed.Obj(post, "record");
                return Event("bluesky:" + uri, new BlueskyNewPostOutput(
                    Feed.Cap(record.Str("text")), $"https://bsky.app/profile/{handle}/post/{uri[(uri.LastIndexOf('/') + 1)..]}",
                    handle, Feed.Date(record.Str("createdAt")), uri, (int)post.Num("likeCount")));
            }));
    }
}

public sealed record BlueskyCreatePostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(300, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        DataType(DataType.MultilineText),
        Description("Texte du post, de 1 à 300 caractères")] string Text);

public sealed record BlueskyCreatePostOutput(
    [property: Description("Texte publié")] string Text,
    [property: Description("Adresse du post sur bsky.app")] string Url,
    [property: Description("Identifiant technique (URI) du post")] string Uri);

public sealed class BlueskyCreatePostReaction(IHttpClientFactory httpClients) : Reaction<BlueskyCreatePostParams, BlueskyCreatePostOutput>
{
    public override string Type => "bluesky.create_post";
    public override string Description => "Publie un post sur Bluesky.";

    protected override async Task<BlueskyCreatePostOutput> ExecuteAsync(BlueskyCreatePostParams p, ReactionContext ctx, CancellationToken ct)
    {
        var handle = await Credentials.ReadAsync(ctx.Connection, "handle", ct);
        var password = await Credentials.ReadAsync(ctx.Connection, "app_password", ct);
        var http = Feed.Client(httpClients);

        var session = await ConnectorHttp.SendJsonAsync(http, HttpMethod.Post, BlueskyApi.Pds + "com.atproto.server.createSession",
            new Dictionary<string, string> { ["identifier"] = handle.TrimStart('@'), ["password"] = password }, ct, null, "Bluesky");
        var jwt = session.Str("accessJwt");
        var did = session.Str("did");
        if (jwt == "" || did == "")
        {
            throw new PermanentNodeException("access_denied", "Bluesky did not open a session: check the handle and the app password.");
        }

        var record = new Dictionary<string, object>
        {
            ["$type"] = "app.bsky.feed.post",
            ["text"] = p.Text,
            ["createdAt"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"),
        };
        var created = await ConnectorHttp.SendJsonAsync(http, HttpMethod.Post, BlueskyApi.Pds + "com.atproto.repo.createRecord",
            new Dictionary<string, object> { ["repo"] = did, ["collection"] = "app.bsky.feed.post", ["record"] = record },
            ct, ConnectorHttp.Bearer(jwt), "Bluesky");
        var uri = created.Str("uri");
        return new BlueskyCreatePostOutput(p.Text,
            $"https://bsky.app/profile/{handle.TrimStart('@')}/post/{uri[(uri.LastIndexOf('/') + 1)..]}", uri);
    }
}

// ---- Mastodon ----

public sealed record MastodonStatusOutput(
    [property: Description("Identifiant du statut")] string Id,
    [property: Description("Texte du statut, sans balises HTML")] string Text,
    [property: Description("Adresse du statut")] string Url,
    [property: Description("Compte qui a publié le statut")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Adresse de la première pièce jointe (vide s'il n'y en a pas)")] string MediaUrl);

internal static class MastodonApi
{
    public const string InstancePattern = @"^https://\S+$";
    public const string InstanceMessage = "Le champ {0} doit être l'adresse https de l'instance, par exemple https://mastodon.social.";

    public static string Base(string instanceUrl, string field = "instance_url")
    {
        var uri = Feed.PublicUri(instanceUrl, field, httpsOnly: true);
        return $"https://{uri.Authority}";
    }

    public static IEnumerable<TriggerEvent> Statuses(JsonElement json, string host, Func<string, MastodonStatusOutput, TriggerEvent> make) =>
        json.ValueKind != JsonValueKind.Array ? [] : json.EnumerateArray().Select(s =>
        {
            var shown = s.TryGetProperty("reblog", out var r) && r.ValueKind == JsonValueKind.Object ? r : s;
            var media = Feed.Arr(shown, "media_attachments").FirstOrDefault();
            return make($"mastodon:{host}:{s.Str("id")}", new MastodonStatusOutput(
                s.Str("id"), Feed.Clean(shown.Str("content")), s.Str("url"), Feed.Obj(s, "account").Str("acct"),
                Feed.Date(s.Str("created_at")), media.Str("url")));
        });
}

public sealed record MastodonAccountPostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(MastodonApi.InstancePattern, ErrorMessage = MastodonApi.InstanceMessage),
        DefaultValue("https://mastodon.social"),
        Display(Prompt = "https://mastodon.social"),
        Description("Adresse de l'instance Mastodon du compte")] string InstanceUrl,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^@?[A-Za-z0-9_.-]+(@[A-Za-z0-9.-]+)?$", ErrorMessage = "Le champ {0} doit être un nom de compte, par exemple Gargron ou nom@autre.instance."),
        Display(Prompt = "Gargron"),
        Description("Nom du compte à suivre, sans @ (ou nom@instance pour un compte distant)")] string Acct);

public sealed class MastodonNewAccountPostTrigger(IHttpClientFactory httpClients)
    : Trigger<MastodonAccountPostParams, MastodonStatusOutput>
{
    public override string Type => "mastodon.new_post_from_account";
    public override string Description => "Se déclenche quand un compte Mastodon publie un nouveau statut.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(MastodonAccountPostParams p, TriggerContext ctx, CancellationToken ct)
    {
        var baseUrl = MastodonApi.Base(p.InstanceUrl);
        var http = Feed.Client(httpClients);
        var account = await ConnectorHttp.GetJsonAsync(http,
            $"{baseUrl}/api/v1/accounts/lookup?acct={Uri.EscapeDataString(p.Acct.TrimStart('@'))}", ct, null, "Mastodon");
        var id = account.Str("id");
        if (id == "")
        {
            throw new PermanentNodeException("not_found", $"Mastodon found no account \"{p.Acct}\".");
        }
        var statuses = await ConnectorHttp.GetJsonAsync(http,
            $"{baseUrl}/api/v1/accounts/{Uri.EscapeDataString(id)}/statuses?limit=10&exclude_replies=true", ct, null, "Mastodon");
        return Feed.Result(MastodonApi.Statuses(statuses, new Uri(baseUrl).Host, Event));
    }
}

public sealed record MastodonHashtagPostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(MastodonApi.InstancePattern, ErrorMessage = MastodonApi.InstanceMessage),
        DefaultValue("https://mastodon.social"),
        Display(Prompt = "https://mastodon.social"),
        Description("Adresse de l'instance Mastodon dont la ligne de temps publique est lue")] string InstanceUrl,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^#?\w{1,100}$", ErrorMessage = "Le champ {0} doit être un hashtag simple, par exemple python."),
        Display(Prompt = "python"),
        Description("Hashtag à suivre, avec ou sans #")] string Hashtag);

public sealed class MastodonNewHashtagPostTrigger(IHttpClientFactory httpClients)
    : Trigger<MastodonHashtagPostParams, MastodonStatusOutput>
{
    public override string Type => "mastodon.new_post_with_hashtag";
    public override string Description => "Se déclenche quand un nouveau statut public contient un hashtag.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(MastodonHashtagPostParams p, TriggerContext ctx, CancellationToken ct)
    {
        var baseUrl = MastodonApi.Base(p.InstanceUrl);
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"{baseUrl}/api/v1/timelines/tag/{Uri.EscapeDataString(p.Hashtag.TrimStart('#'))}?limit=10", ct, null, "Mastodon");
        return Feed.Result(MastodonApi.Statuses(json, new Uri(baseUrl).Host, Event));
    }
}

public sealed record MastodonPostStatusParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(500, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        DataType(DataType.MultilineText),
        Description("Texte du statut, de 1 à 500 caractères")] string Text,
    [property: AllowedValues("public", "unlisted", "private", ErrorMessage = "Le champ {0} doit valoir public, unlisted ou private."),
        DefaultValue("public"),
        Description("Visibilité : public, unlisted (non listé) ou private (abonnés uniquement)")] string Visibility = "public");

public sealed record MastodonPostStatusOutput(
    [property: Description("Identifiant du statut publié")] string Id,
    [property: Description("Adresse du statut publié")] string Url);

public sealed class MastodonPostStatusReaction(IHttpClientFactory httpClients) : Reaction<MastodonPostStatusParams, MastodonPostStatusOutput>
{
    public override string Type => "mastodon.post_status";
    public override string Description => "Publie un statut sur Mastodon.";

    protected override async Task<MastodonPostStatusOutput> ExecuteAsync(MastodonPostStatusParams p, ReactionContext ctx, CancellationToken ct)
    {
        var baseUrl = MastodonApi.Base(await Credentials.ReadAsync(ctx.Connection, "instance_url", ct));
        var token = await Credentials.ReadAsync(ctx.Connection, "access_token", ct);
        var json = await ConnectorHttp.SendJsonAsync(Feed.Client(httpClients), HttpMethod.Post, baseUrl + "/api/v1/statuses",
            new Dictionary<string, string> { ["status"] = p.Text, ["visibility"] = p.Visibility }, ct,
            r => { r.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token); r.Headers.Add("Idempotency-Key", ctx.IdempotencyKey); },
            "Mastodon");
        return new MastodonPostStatusOutput(json.Str("id"), json.Str("url"));
    }
}
