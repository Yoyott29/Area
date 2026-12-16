using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

// ---- Hacker News (Algolia) ----

public sealed record HackerNewsStoryOutput(
    [property: Description("Identifiant de l'histoire sur Hacker News")] string Id,
    [property: Description("Titre de l'histoire")] string Title,
    [property: Description("Adresse de l'article lié (ou de la discussion s'il n'y en a pas)")] string Url,
    [property: Description("Adresse de la discussion sur Hacker News")] string DiscussionUrl,
    [property: Description("Auteur de l'histoire")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Nombre de points")] int Points,
    [property: Description("Nombre de commentaires")] int CommentsCount);

internal static class HackerNews
{
    public static TriggerEvent? ToEvent(JsonElement hit, Func<string, HackerNewsStoryOutput, TriggerEvent> make)
    {
        var id = hit.Str("objectID");
        var title = hit.Str("title");
        if (id == "" || title == "")
        {
            return null;
        }
        var discussion = "https://news.ycombinator.com/item?id=" + id;
        var url = hit.Str("url");
        return make("hn:" + id, new HackerNewsStoryOutput(id, title, url != "" ? url : discussion, discussion,
            hit.Str("author"), Feed.Date(hit.Str("created_at")), (int)hit.Num("points"), (int)hit.Num("num_comments")));
    }
}

public sealed record HackerNewsStoryMatchingParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(100, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Display(Prompt = "rust"),
        Description("Mot-clé recherché dans les histoires")] string Keyword);

public sealed class HackerNewsStoryMatchingTrigger(IHttpClientFactory httpClients)
    : Trigger<HackerNewsStoryMatchingParams, HackerNewsStoryOutput>
{
    public override string Type => "hackernews.new_story_matching";
    public override string Description => "Se déclenche quand une nouvelle histoire Hacker News contient un mot-clé.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(HackerNewsStoryMatchingParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            "https://hn.algolia.com/api/v1/search_by_date?tags=story&hitsPerPage=10&query=" + Uri.EscapeDataString(p.Keyword.Trim()),
            ct, null, "Hacker News");
        return Feed.Result(Feed.Arr(json, "hits").Select(h => HackerNews.ToEvent(h, Event)).OfType<TriggerEvent>());
    }
}

public sealed record HackerNewsTopStoryParams(
    [property: Range(1, 5000, ErrorMessage = ValidationMessages.Range),
        DefaultValue(100),
        Description("Nombre minimal de points pour déclencher")] int MinPoints = 100);

public sealed class HackerNewsTopStoryTrigger(IHttpClientFactory httpClients)
    : Trigger<HackerNewsTopStoryParams, HackerNewsStoryOutput>
{
    public override string Type => "hackernews.top_story_above";
    public override string Description => "Se déclenche quand une histoire de la page d'accueil de Hacker News dépasse un nombre de points.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(HackerNewsTopStoryParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            "https://hn.algolia.com/api/v1/search?tags=front_page&hitsPerPage=30", ct, null, "Hacker News");
        // The key is the story id: each story fires once, the first time it is seen above the threshold.
        return Feed.Result(Feed.Arr(json, "hits").Where(h => h.Num("points") >= p.MinPoints)
            .OrderByDescending(h => h.Num("points"))
            .Select(h => HackerNews.ToEvent(h, Event)).OfType<TriggerEvent>());
    }
}

// ---- DEV ----

public sealed record DevToNewArticleParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9_]{1,30}$", ErrorMessage = "Le champ {0} doit être un tag simple (lettres, chiffres, _)."),
        Display(Prompt = "python"),
        Description("Tag DEV à suivre")] string Tag);

public sealed record DevToNewArticleOutput(
    [property: Description("Identifiant de l'article")] string Id,
    [property: Description("Titre de l'article")] string Title,
    [property: Description("Adresse de l'article")] string Url,
    [property: Description("Auteur de l'article")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Description de l'article")] string Summary,
    [property: Description("Tags de l'article, séparés par des virgules")] string Tags,
    [property: Description("Adresse de l'image de couverture")] string ImageUrl,
    [property: Description("Nombre de réactions")] int ReactionsCount);

public sealed class DevToNewArticleTrigger(IHttpClientFactory httpClients) : Trigger<DevToNewArticleParams, DevToNewArticleOutput>
{
    public override string Type => "devto.new_article";
    public override string Description => "Se déclenche quand un nouvel article est publié sur DEV avec un tag donné.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(DevToNewArticleParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://dev.to/api/articles?per_page=10&state=fresh&tag={Uri.EscapeDataString(p.Tag.ToLowerInvariant())}", ct, null, "DEV");
        if (json.ValueKind != JsonValueKind.Array)
        {
            return Feed.Result([]);
        }
        return Feed.Result(json.EnumerateArray().Select(a =>
        {
            var user = Feed.Obj(a, "user");
            var author = user.Str("name") is { Length: > 0 } n ? n : user.Str("username");
            return Event("devto:" + a.Str("id"), new DevToNewArticleOutput(
                a.Str("id"), Feed.Clean(a.Str("title"), 500), a.Str("url"), author, Feed.Date(a.Str("published_timestamp")),
                Feed.Clean(a.Str("description")), string.Join(", ", Feed.Strings(a, "tag_list")),
                a.Str("cover_image"), (int)a.Num("public_reactions_count")));
        }));
    }
}

// ---- Stack Overflow ----

public sealed record StackOverflowNewQuestionParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9.+#\-]{1,35}$", ErrorMessage = "Le champ {0} doit être un tag valide, par exemple python ou c#."),
        Display(Prompt = "python"),
        Description("Tag à suivre")] string Tag,
    [property: RegularExpression(@"^[a-z0-9.\-]{2,40}$", ErrorMessage = "Le champ {0} doit être un nom de site Stack Exchange, par exemple stackoverflow."),
        DefaultValue("stackoverflow"),
        Description("Site Stack Exchange (stackoverflow, serverfault, superuser...)")] string Site = "stackoverflow");

public sealed record StackOverflowNewQuestionOutput(
    [property: Description("Identifiant de la question")] string Id,
    [property: Description("Titre de la question")] string Title,
    [property: Description("Adresse de la question")] string Url,
    [property: Description("Auteur de la question")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Tags de la question, séparés par des virgules")] string Tags,
    [property: Description("Score de la question")] int Score,
    [property: Description("Nombre de réponses")] int AnswerCount);

public sealed class StackOverflowNewQuestionTrigger(IHttpClientFactory httpClients)
    : Trigger<StackOverflowNewQuestionParams, StackOverflowNewQuestionOutput>
{
    public override string Type => "stackoverflow.new_question";
    public override string Description => "Se déclenche quand une nouvelle question est posée avec un tag donné.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(StackOverflowNewQuestionParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://api.stackexchange.com/2.3/questions?order=desc&sort=creation&pagesize=10&tagged={Uri.EscapeDataString(p.Tag)}&site={Uri.EscapeDataString(p.Site)}",
            ct, null, "Stack Exchange");
        return Feed.Result(Feed.Arr(json, "items").Select(q =>
            Event("stackoverflow:" + p.Site + ":" + q.Str("question_id"), new StackOverflowNewQuestionOutput(
                q.Str("question_id"), WebUtility.HtmlDecode(q.Str("title")), q.Str("link"),
                WebUtility.HtmlDecode(Feed.Obj(q, "owner").Str("display_name")), Feed.Unix(q.Num("creation_date")),
                string.Join(", ", Feed.Strings(q, "tags")), (int)q.Num("score"), (int)q.Num("answer_count")))));
    }
}

// ---- Lobsters ----

public sealed record LobstersNewStoryParams(
    [property: RegularExpression(@"^[a-z0-9_+\-]{1,30}$", ErrorMessage = "Le champ {0} doit être un tag Lobsters, par exemple rust."),
        Display(Prompt = "rust"),
        Description("Tag à suivre (toutes les histoires si vide)")] string? Tag = null);

public sealed record LobstersNewStoryOutput(
    [property: Description("Identifiant de l'histoire")] string Id,
    [property: Description("Titre de l'histoire")] string Title,
    [property: Description("Adresse de l'article lié (ou de la discussion s'il n'y en a pas)")] string Url,
    [property: Description("Adresse de la discussion sur Lobsters")] string DiscussionUrl,
    [property: Description("Utilisateur qui a posté l'histoire")] string Author,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Tags de l'histoire, séparés par des virgules")] string Tags,
    [property: Description("Score de l'histoire")] int Score);

public sealed class LobstersNewStoryTrigger(IHttpClientFactory httpClients) : Trigger<LobstersNewStoryParams, LobstersNewStoryOutput>
{
    public override string Type => "lobsters.new_story";
    public override string Description => "Se déclenche quand une nouvelle histoire est postée sur Lobsters.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(LobstersNewStoryParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients), "https://lobste.rs/newest.json", ct, null, "Lobsters");
        if (json.ValueKind != JsonValueKind.Array)
        {
            return Feed.Result([]);
        }
        var tag = p.Tag?.Trim().ToLowerInvariant();
        return Feed.Result(json.EnumerateArray()
            .Where(s => string.IsNullOrEmpty(tag) || Feed.Strings(s, "tags").Contains(tag))
            .Select(s =>
            {
                var discussion = s.Str("comments_url");
                var url = s.Str("url");
                var submitter = s.Str("submitter_user");
                return Event("lobsters:" + s.Str("short_id"), new LobstersNewStoryOutput(
                    s.Str("short_id"), Feed.Clean(s.Str("title"), 500), url != "" ? url : discussion, discussion,
                    submitter.StartsWith('{') ? Feed.Obj(s, "submitter_user").Str("username") : submitter,
                    Feed.Date(s.Str("created_at")), string.Join(", ", Feed.Strings(s, "tags")), (int)s.Num("score")));
            }));
    }
}
