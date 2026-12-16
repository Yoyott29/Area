using System.ComponentModel;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class AnimalsService
{
    public static IServiceCollection AddAnimalsService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("animals", "Animaux", AuthKind.None)
        {
            Category = ServiceCategories.Media,
            Color = "#EC4899",
            Icon = null,
            Description = "Photos de chiens et de chats, et faits amusants sur les chats.",
        });
        services.AddNode<RandomDogImageReaction>();
        services.AddNode<RandomCatImageReaction>();
        return services.AddNode<CatFactReaction>();
    }
}

public sealed record ImageOutput(
    [property: Description("Adresse de l'image")] string ImageUrl);

public sealed record CatFactOutput(
    [property: Description("Fait amusant sur les chats (en anglais)")] string Fact);

public sealed class RandomDogImageReaction(IHttpClientFactory httpClients) : Reaction<NoParams, ImageOutput>
{
    public override string Type => "animals.random_dog_image";

    public override string Description => "Récupère la photo d'un chien au hasard.";

    protected override async Task<ImageOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName),
            "https://dog.ceo/api/breeds/image/random", ct, service: "Dog CEO");
        return new ImageOutput(json.Str("message"));
    }
}

public sealed class RandomCatImageReaction(IHttpClientFactory httpClients) : Reaction<NoParams, ImageOutput>
{
    public override string Type => "animals.random_cat_image";

    public override string Description => "Récupère la photo d'un chat au hasard.";

    protected override async Task<ImageOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName),
            "https://api.thecatapi.com/v1/images/search", ct, service: "TheCatAPI");
        var url = json.ValueKind == System.Text.Json.JsonValueKind.Array && json.GetArrayLength() > 0 ? json[0].Str("url") : "";
        return url == "" ? throw new TransientNodeException("TheCatAPI returned no image.") : new ImageOutput(url);
    }
}

public sealed class CatFactReaction(IHttpClientFactory httpClients) : Reaction<NoParams, CatFactOutput>
{
    public override string Type => "animals.cat_fact";

    public override string Description => "Récupère un fait amusant sur les chats.";

    protected override async Task<CatFactOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName),
            "https://catfact.ninja/fact", ct, service: "Cat Fact");
        return new CatFactOutput(json.Str("fact"));
    }
}
