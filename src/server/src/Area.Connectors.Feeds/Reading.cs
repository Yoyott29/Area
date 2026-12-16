using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

// ---- RSS ----

public sealed record RssNewItemParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(Feed.UrlPattern, ErrorMessage = Feed.UrlMessage),
        Display(Prompt = "https://exemple.com/feed.xml"),
        Description("Adresse du flux RSS 2.0 ou Atom")] string FeedUrl);

public sealed class RssNewItemTrigger(IHttpClientFactory httpClients) : Trigger<RssNewItemParams, FeedItemOutput>
{
    public override string Type => "rss.new_item";
    public override string Description => "Se déclenche quand un nouvel élément est publié dans un flux RSS ou Atom.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(RssNewItemParams p, TriggerContext ctx, CancellationToken ct)
    {
        var uri = Feed.PublicUri(p.FeedUrl, "feed_url");
        var xml = await ConnectorHttp.GetStringAsync(Feed.Client(httpClients), uri.AbsoluteUri, ct, null, "The feed");
        return Feed.Result(Feed.Parse(xml).Select(e =>
            Event("rss:" + e.Id, new FeedItemOutput(e.Id, e.Title, e.Url, e.Author, e.PublishedAt, e.Summary))));
    }
}

// ---- YouTube ----

public sealed record YouTubeNewVideoParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^UC[\w-]{22}$", ErrorMessage = "Le champ {0} doit être un identifiant de chaîne commençant par UC (24 caractères)."),
        Display(Prompt = "UCBJycsmduvYEL83R_U4JriQ"),
        Description("Identifiant de la chaîne YouTube (commence par UC)")] string ChannelId);

public sealed record YouTubeNewVideoOutput(
    [property: Description("Identifiant de la vidéo")] string VideoId,
    [property: Description("Titre de la vidéo")] string Title,
    [property: Description("Adresse de la vidéo")] string Url,
    [property: Description("Nom de la chaîne")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Adresse de la miniature")] string ThumbnailUrl,
    [property: Description("Description de la vidéo")] string Summary);

public sealed class YouTubeNewVideoTrigger(IHttpClientFactory httpClients) : Trigger<YouTubeNewVideoParams, YouTubeNewVideoOutput>
{
    public override string Type => "youtube.new_video";
    public override string Description => "Se déclenche quand une chaîne YouTube publie une nouvelle vidéo.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(YouTubeNewVideoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var xml = await ConnectorHttp.GetStringAsync(Feed.Client(httpClients),
            "https://www.youtube.com/feeds/videos.xml?channel_id=" + Uri.EscapeDataString(p.ChannelId), ct, null, "YouTube");
        return Feed.Result(Feed.Parse(xml).Where(e => e.ExternalId != "").Select(e =>
            Event("youtube:" + e.ExternalId, new YouTubeNewVideoOutput(
                e.ExternalId, e.Title, "https://www.youtube.com/watch?v=" + e.ExternalId, e.Author, e.PublishedAt,
                e.ThumbnailUrl != "" ? e.ThumbnailUrl : $"https://i.ytimg.com/vi/{e.ExternalId}/hqdefault.jpg", e.Summary))));
    }
}

// ---- arXiv ----

public sealed record ArxivNewPaperParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(200, MinimumLength = 2, ErrorMessage = ValidationMessages.Length),
        Display(Prompt = "cat:cs.AI ou large language models"),
        Description("Recherche arXiv : des mots-clés, ou une requête comme cat:cs.AI ou au:Hinton")] string Query);

public sealed record ArxivNewPaperOutput(
    [property: Description("Identifiant arXiv de l'article")] string Id,
    [property: Description("Titre de l'article")] string Title,
    [property: Description("Adresse de la page de l'article")] string Url,
    [property: Description("Adresse du PDF")] string PdfUrl,
    [property: Description("Auteurs, séparés par des virgules")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Résumé de l'article")] string Summary);

public sealed class ArxivNewPaperTrigger(IHttpClientFactory httpClients) : Trigger<ArxivNewPaperParams, ArxivNewPaperOutput>
{
    public override string Type => "arxiv.new_paper";
    public override string Description => "Se déclenche quand un nouvel article scientifique correspond à une recherche arXiv.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(15);

    protected override async Task<PollResult> PollAsync(ArxivNewPaperParams p, TriggerContext ctx, CancellationToken ct)
    {
        var query = p.Query.Trim();
        // Bare words are searched everywhere, as a phrase.
        if (!query.Contains(':'))
        {
            query = $"all:\"{query.Replace("\"", "")}\"";
        }
        var xml = await ConnectorHttp.GetStringAsync(Feed.Client(httpClients),
            "https://export.arxiv.org/api/query?search_query=" + Uri.EscapeDataString(query)
            + "&sortBy=submittedDate&sortOrder=descending&max_results=10", ct, null, "arXiv");
        return Feed.Result(Feed.Parse(xml).Select(e =>
        {
            var id = e.Id.Contains("/abs/") ? e.Id[(e.Id.LastIndexOf("/abs/", StringComparison.Ordinal) + 5)..] : e.Id;
            var url = e.Url != "" ? e.Url : e.Id;
            return Event("arxiv:" + id, new ArxivNewPaperOutput(id, e.Title, url, url.Replace("/abs/", "/pdf/"), e.Author, e.PublishedAt, e.Summary));
        }));
    }
}

// ---- Wikipedia ----

internal static class WikipediaNames
{
    public const string LangPattern = @"^[a-z]{2,3}(-[a-z]+)?$";
    public const string LangMessage = "Le champ {0} doit être un code de langue Wikipédia, par exemple fr ou en.";

    public static string Slug(string title) => Uri.EscapeDataString(title.Trim().Replace(' ', '_'));
}

public sealed record WikipediaPageEditedParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Display(Prompt = "Paris"),
        Description("Titre de la page à surveiller")] string Title,
    [property: RegularExpression(WikipediaNames.LangPattern, ErrorMessage = WikipediaNames.LangMessage),
        DefaultValue("fr"),
        Description("Langue de Wikipédia (fr, en, de...)")] string Lang = "fr");

public sealed record WikipediaPageEditedOutput(
    [property: Description("Titre de la page")] string Title,
    [property: Description("Adresse de la page")] string Url,
    [property: Description("Contributeur qui a fait la modification")] string Editor,
    [property: Description("Date de la modification (ISO 8601)")] string EditedAt,
    [property: Description("Commentaire de la modification")] string Comment,
    [property: Description("Numéro de la révision")] long RevisionId);

public sealed class WikipediaPageEditedTrigger(IHttpClientFactory httpClients)
    : Trigger<WikipediaPageEditedParams, WikipediaPageEditedOutput>
{
    public override string Type => "wikipedia.page_edited";
    public override string Description => "Se déclenche quand une page Wikipédia est modifiée.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(WikipediaPageEditedParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://{p.Lang}.wikipedia.org/w/api.php?action=query&prop=revisions&redirects=1&rvprop=ids%7Ctimestamp%7Cuser%7Ccomment&rvlimit=5&format=json&formatversion=2&titles="
            + Uri.EscapeDataString(p.Title.Trim()), ct, null, "Wikipedia");
        var page = Feed.Arr(Feed.Obj(json, "query"), "pages").FirstOrDefault();
        if (page.ValueKind != JsonValueKind.Object || page.TryGetProperty("missing", out _))
        {
            throw new PermanentNodeException("not_found", $"The Wikipedia page \"{p.Title}\" does not exist.");
        }

        var title = page.Str("title");
        var url = $"https://{p.Lang}.wikipedia.org/wiki/{WikipediaNames.Slug(title)}";
        return Feed.Result(Feed.Arr(page, "revisions").Select(r =>
            Event($"wikipedia:{p.Lang}:{(long)r.Num("revid")}", new WikipediaPageEditedOutput(
                title, url, r.Str("user"), Feed.Date(r.Str("timestamp")), Feed.Cap(r.Str("comment"), 300), (long)r.Num("revid")))));
    }
}

public sealed record WikipediaGetSummaryParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Display(Prompt = "Tour Eiffel"),
        Description("Titre de l'article")] string Title,
    [property: RegularExpression(WikipediaNames.LangPattern, ErrorMessage = WikipediaNames.LangMessage),
        DefaultValue("fr"),
        Description("Langue de Wikipédia (fr, en, de...)")] string Lang = "fr");

public sealed record WikipediaGetSummaryOutput(
    [property: Description("Titre de l'article")] string Title,
    [property: Description("Résumé de l'article")] string Extract,
    [property: Description("Courte description de l'article")] string Description,
    [property: Description("Adresse de l'article")] string Url,
    [property: Description("Adresse de l'image de l'article (vide s'il n'y en a pas)")] string ThumbnailUrl);

public sealed class WikipediaGetSummaryReaction(IHttpClientFactory httpClients)
    : Reaction<WikipediaGetSummaryParams, WikipediaGetSummaryOutput>
{
    public override string Type => "wikipedia.get_summary";
    public override string Description => "Récupère le résumé d'un article Wikipédia.";

    protected override async Task<WikipediaGetSummaryOutput> ExecuteAsync(WikipediaGetSummaryParams p, ReactionContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://{p.Lang}.wikipedia.org/api/rest_v1/page/summary/{WikipediaNames.Slug(p.Title)}", ct, null, "Wikipedia");
        return new WikipediaGetSummaryOutput(
            Feed.Clean(json.Str("title"), 300),
            Feed.Cap(json.Str("extract")),
            Feed.Cap(json.Str("description"), 300),
            Feed.Obj(Feed.Obj(Feed.Obj(json, "content_urls"), "desktop"), "page") is { ValueKind: JsonValueKind.String } page ? page.GetString()! : "",
            Feed.Obj(json, "thumbnail").Str("source"));
    }
}
