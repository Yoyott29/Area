using System.Net;
using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Feeds;

public static class FeedsConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "feeds";

    public static IServiceCollection AddFeedsConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        // Stack Exchange and NuGet always answer compressed.
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 3,
            });

        AddReadingServices(services);
        AddDeveloperServices(services);
        AddSocialServices(services);
        return services;
    }

    private static void AddReadingServices(IServiceCollection services)
    {
        services.AddService(new ServiceInfo("rss", "RSS / Atom", AuthKind.None)
        {
            Category = ServiceCategories.Media, Color = "#FFA500", Icon = "rss",
            Description = "Suivez n'importe quel flux RSS ou Atom : chaque nouvel article déclenche votre automatisation.",
        });
        services.AddNode<RssNewItemTrigger>();

        services.AddService(new ServiceInfo("youtube", "YouTube", AuthKind.None)
        {
            Category = ServiceCategories.Media, Color = "#FF0000", Icon = "youtube",
            Description = "Soyez prévenu dès qu'une chaîne YouTube publie une nouvelle vidéo.",
        });
        services.AddNode<YouTubeNewVideoTrigger>();

        services.AddService(new ServiceInfo("arxiv", "arXiv", AuthKind.None)
        {
            Category = ServiceCategories.Data, Color = "#B31B1B", Icon = "arxiv",
            Description = "Suivez les nouvelles publications scientifiques d'arXiv pour une recherche donnée.",
        });
        services.AddNode<ArxivNewPaperTrigger>();

        services.AddService(new ServiceInfo("wikipedia", "Wikipédia", AuthKind.None)
        {
            Category = ServiceCategories.Data, Color = "#000000", Icon = "wikipedia",
            Description = "Surveillez les modifications d'une page Wikipédia ou récupérez le résumé d'un article.",
        });
        services.AddNode<WikipediaPageEditedTrigger>();
        services.AddNode<WikipediaGetSummaryReaction>();
    }

    private static void AddDeveloperServices(IServiceCollection services)
    {
        services.AddService(new ServiceInfo("hackernews", "Hacker News", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#FF6600", Icon = "ycombinator",
            Description = "Suivez les histoires de Hacker News par mot-clé ou celles qui dépassent un seuil de points.",
        });
        services.AddNode<HackerNewsStoryMatchingTrigger>();
        services.AddNode<HackerNewsTopStoryTrigger>();

        services.AddService(new ServiceInfo("devto", "DEV", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#0A0A0A", Icon = "devdotto",
            Description = "Soyez prévenu des nouveaux articles publiés sur DEV pour un tag donné.",
        });
        services.AddNode<DevToNewArticleTrigger>();

        services.AddService(new ServiceInfo("stackoverflow", "Stack Overflow", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#F58025", Icon = "stackoverflow",
            Description = "Suivez les nouvelles questions posées sur Stack Overflow (ou un autre site Stack Exchange) pour un tag.",
        });
        services.AddNode<StackOverflowNewQuestionTrigger>();

        services.AddService(new ServiceInfo("lobsters", "Lobsters", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#AC130D", Icon = "lobsters",
            Description = "Suivez les nouvelles histoires de la communauté technique Lobsters.",
        });
        services.AddNode<LobstersNewStoryTrigger>();

        AddPackageServices(services);

        services.AddService(new ServiceInfo("gitlab", "GitLab", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Developer, Color = "#FC6D26", Icon = "gitlab",
            Description = "Suivez les issues et les versions d'un projet GitLab, ou créez des issues.",
            AuthHelp = "Create a personal access token with the api scope. It is only needed to create issues; triggers work anonymously on public projects.",
            AuthHelpUrl = "https://gitlab.com/-/user_settings/personal_access_tokens",
            CredentialFields = [new CredentialField("token", "Personal access token")],
        });
        services.AddNode<GitLabNewIssueTrigger>();
        services.AddNode<GitLabNewReleaseTrigger>();
        services.AddNode<GitLabCreateIssueReaction>();
    }

    private static void AddPackageServices(IServiceCollection services)
    {
        services.AddService(new ServiceInfo("npm", "npm", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#CB3837", Icon = "npm",
            Description = "Soyez prévenu de la publication d'une nouvelle version d'un paquet npm.",
        });
        services.AddNode<NpmNewVersionTrigger>();

        services.AddService(new ServiceInfo("pypi", "PyPI", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#3775A9", Icon = "pypi",
            Description = "Soyez prévenu de la publication d'une nouvelle version d'un paquet Python sur PyPI.",
        });
        services.AddNode<PyPiNewReleaseTrigger>();

        services.AddService(new ServiceInfo("dockerhub", "Docker Hub", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#2496ED", Icon = "docker",
            Description = "Soyez prévenu quand un tag d'image est publié ou mis à jour sur Docker Hub.",
        });
        services.AddNode<DockerHubNewTagTrigger>();

        services.AddService(new ServiceInfo("crates", "crates.io", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#E57324", Icon = "rust",
            Description = "Soyez prévenu de la publication d'une nouvelle version d'une crate Rust.",
        });
        services.AddNode<CratesNewVersionTrigger>();

        services.AddService(new ServiceInfo("nuget", "NuGet", AuthKind.None)
        {
            Category = ServiceCategories.Developer, Color = "#004880", Icon = "nuget",
            Description = "Soyez prévenu de la publication d'une nouvelle version d'un paquet NuGet.",
        });
        services.AddNode<NuGetNewVersionTrigger>();
    }

    private static void AddSocialServices(IServiceCollection services)
    {
        services.AddService(new ServiceInfo("reddit", "Reddit", AuthKind.None)
        {
            Category = ServiceCategories.Social, Color = "#FF4500", Icon = "reddit",
            Description = "Suivez les nouveaux posts d'un subreddit, avec un filtre optionnel par mot-clé.",
        });
        services.AddNode<RedditNewPostTrigger>();

        services.AddService(new ServiceInfo("bluesky", "Bluesky", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Social, Color = "#1185FE", Icon = "bluesky",
            Description = "Suivez les publications d'un compte Bluesky ou publiez vous-même un post.",
            AuthHelp = "Create an app password in Bluesky settings and paste it with your handle (for example name.bsky.social). Only needed to publish.",
            AuthHelpUrl = "https://bsky.app/settings/app-passwords",
            CredentialFields =
            [
                new CredentialField("handle", "Handle", Secret: false, Placeholder: "name.bsky.social"),
                new CredentialField("app_password", "App password"),
            ],
        });
        services.AddNode<BlueskyNewPostTrigger>();
        services.AddNode<BlueskyCreatePostReaction>();

        services.AddService(new ServiceInfo("mastodon", "Mastodon", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Social, Color = "#6364FF", Icon = "mastodon",
            Description = "Suivez un compte ou un hashtag Mastodon, ou publiez un statut.",
            AuthHelp = "In your instance, open Preferences > Development, create an application with the write:statuses scope and paste its access token with the instance address. Only needed to publish.",
            AuthHelpUrl = "https://mastodon.social/settings/applications",
            CredentialFields =
            [
                new CredentialField("instance_url", "Instance URL", Secret: false, Placeholder: "https://mastodon.social"),
                new CredentialField("access_token", "Access token"),
            ],
        });
        services.AddNode<MastodonNewAccountPostTrigger>();
        services.AddNode<MastodonNewHashtagPostTrigger>();
        services.AddNode<MastodonPostStatusReaction>();
    }
}
