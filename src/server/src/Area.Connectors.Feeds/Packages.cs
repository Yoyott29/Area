using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

/// <summary>Output shared by the package registries triggers (npm, PyPI, crates.io, NuGet).</summary>
public sealed record PackageVersionOutput(
    [property: Description("Nom du paquet")] string Package,
    [property: Description("Numéro de la version")] string Version,
    [property: Description("Adresse de la page de cette version")] string Url,
    [property: Description("Description du paquet")] string Summary,
    [property: Description("Date de publication (ISO 8601, vide si inconnue)")] string PublishedAt);

// ---- npm ----

public sealed record NpmNewVersionParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^(@[a-z0-9~._-]+/)?[a-z0-9~._-]+$", ErrorMessage = "Le champ {0} doit être un nom de paquet npm, par exemple react ou @angular/core."),
        Display(Prompt = "react"),
        Description("Nom du paquet npm")] string Package);

public sealed class NpmNewVersionTrigger(IHttpClientFactory httpClients) : Trigger<NpmNewVersionParams, PackageVersionOutput>
{
    public override string Type => "npm.new_version";
    public override string Description => "Se déclenche quand une nouvelle version d'un paquet npm est publiée.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(NpmNewVersionParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://registry.npmjs.org/{p.Package.Replace("/", "%2f")}/latest", ct, null, "npm");
        var version = json.Str("version");
        return version == "" ? Feed.Result([]) : Feed.Result([Event($"npm:{p.Package}@{version}",
            new PackageVersionOutput(p.Package, version, $"https://www.npmjs.com/package/{p.Package}/v/{version}", Feed.Clean(json.Str("description"), 300), ""))]);
    }
}

// ---- PyPI ----

public sealed record PyPiNewReleaseParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "Le champ {0} doit être un nom de paquet PyPI, par exemple requests."),
        Display(Prompt = "requests"),
        Description("Nom du paquet PyPI")] string Package);

public sealed class PyPiNewReleaseTrigger(IHttpClientFactory httpClients) : Trigger<PyPiNewReleaseParams, PackageVersionOutput>
{
    public override string Type => "pypi.new_release";
    public override string Description => "Se déclenche quand une nouvelle version d'un paquet est publiée sur PyPI.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(PyPiNewReleaseParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://pypi.org/pypi/{Uri.EscapeDataString(p.Package)}/json", ct, null, "PyPI");
        var info = Feed.Obj(json, "info");
        var version = info.Str("version");
        if (version == "")
        {
            return Feed.Result([]);
        }
        var uploaded = Feed.Arr(json, "urls").FirstOrDefault().Str("upload_time_iso_8601");
        return Feed.Result([Event($"pypi:{p.Package.ToLowerInvariant()}@{version}", new PackageVersionOutput(
            info.Str("name") is { Length: > 0 } name ? name : p.Package, version,
            $"https://pypi.org/project/{Uri.EscapeDataString(p.Package)}/{Uri.EscapeDataString(version)}/",
            Feed.Clean(info.Str("summary"), 300), Feed.Date(uploaded)))]);
    }
}

// ---- Docker Hub ----

public sealed record DockerHubNewTagParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^([a-z0-9._-]+/)?[a-z0-9._-]+$", ErrorMessage = "Le champ {0} doit être un dépôt Docker Hub, par exemple library/nginx."),
        Display(Prompt = "library/nginx"),
        Description("Dépôt Docker Hub, au format organisation/image (library/nginx pour une image officielle)")] string Repository);

public sealed record DockerHubNewTagOutput(
    [property: Description("Dépôt Docker Hub")] string Repository,
    [property: Description("Nom du tag")] string Tag,
    [property: Description("Empreinte (digest) de l'image")] string Digest,
    [property: Description("Date de dernière mise à jour du tag (ISO 8601)")] string PublishedAt,
    [property: Description("Adresse du dépôt sur Docker Hub")] string Url);

public sealed class DockerHubNewTagTrigger(IHttpClientFactory httpClients) : Trigger<DockerHubNewTagParams, DockerHubNewTagOutput>
{
    public override string Type => "dockerhub.new_tag";
    public override string Description => "Se déclenche quand un tag d'image est publié ou mis à jour sur Docker Hub.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(DockerHubNewTagParams p, TriggerContext ctx, CancellationToken ct)
    {
        var repo = p.Repository.Contains('/') ? p.Repository : "library/" + p.Repository;
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://hub.docker.com/v2/repositories/{repo}/tags?page_size=10&ordering=last_updated", ct, null, "Docker Hub");
        var url = repo.StartsWith("library/") ? $"https://hub.docker.com/_/{repo[8..]}" : $"https://hub.docker.com/r/{repo}";
        // A tag that is pushed again gets a new last_updated, so it fires again.
        return Feed.Result(Feed.Arr(json, "results").Select(t =>
            Event($"dockerhub:{repo}:{t.Str("name")}:{t.Str("last_updated")}",
                new DockerHubNewTagOutput(repo, t.Str("name"), t.Str("digest"), Feed.Date(t.Str("last_updated")), url))));
    }
}

// ---- crates.io ----

public sealed record CratesNewVersionParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9_-]+$", ErrorMessage = "Le champ {0} doit être un nom de crate, par exemple serde."),
        Display(Prompt = "serde"),
        Description("Nom de la crate")] string Crate);

public sealed class CratesNewVersionTrigger(IHttpClientFactory httpClients) : Trigger<CratesNewVersionParams, PackageVersionOutput>
{
    public override string Type => "crates.new_version";
    public override string Description => "Se déclenche quand une nouvelle version d'une crate est publiée sur crates.io.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(CratesNewVersionParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://crates.io/api/v1/crates/{Uri.EscapeDataString(p.Crate)}/versions?per_page=10", ct, null, "crates.io");
        return Feed.Result(Feed.Arr(json, "versions").Where(v => !(v.TryGetProperty("yanked", out var y) && y.ValueKind == JsonValueKind.True))
            .Select(v => Event($"crates:{p.Crate}@{v.Str("num")}", new PackageVersionOutput(
                p.Crate, v.Str("num"), $"https://crates.io/crates/{p.Crate}/{v.Str("num")}",
                Feed.Cap(v.Str("description"), 300), Feed.Date(v.Str("created_at"))))));
    }
}

// ---- NuGet ----

public sealed record NuGetNewVersionParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "Le champ {0} doit être un identifiant de paquet NuGet, par exemple Newtonsoft.Json."),
        Display(Prompt = "Newtonsoft.Json"),
        Description("Identifiant du paquet NuGet")] string Package,
    [property: DefaultValue(false),
        Description("Inclure les préversions (alpha, beta, rc)")] bool IncludePrerelease = false);

public sealed class NuGetNewVersionTrigger(IHttpClientFactory httpClients) : Trigger<NuGetNewVersionParams, PackageVersionOutput>
{
    public override string Type => "nuget.new_version";
    public override string Description => "Se déclenche quand une nouvelle version d'un paquet est publiée sur NuGet.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(NuGetNewVersionParams p, TriggerContext ctx, CancellationToken ct)
    {
        var id = p.Package.ToLowerInvariant();
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            $"https://api.nuget.org/v3-flatcontainer/{Uri.EscapeDataString(id)}/index.json", ct, null, "NuGet");
        // The index lists versions from the oldest to the newest.
        var versions = Feed.Arr(json, "versions").Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)
            .Where(v => p.IncludePrerelease || !v.Contains('-')).Reverse().Take(Feed.MaxItems);
        return Feed.Result(versions.Select(v => Event($"nuget:{id}@{v}", new PackageVersionOutput(
            p.Package, v, $"https://www.nuget.org/packages/{p.Package}/{v}", "", ""))));
    }
}
