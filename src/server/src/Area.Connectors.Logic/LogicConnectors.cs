using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Logic;

public static class LogicConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "logic";

    /// <summary>The service of the built-in logic nodes. core.condition is not a node: the engine evaluates it.</summary>
    public static readonly ServiceInfo Service = new("core", "Logic & Code", AuthKind.None)
    {
        Category = ServiceCategories.Logic,
        Color = "#8B5CF6",
        Icon = null,
        Description = "Nœuds intégrés : code JavaScript, pause et mise en forme de texte, sans compte à connecter.",
    };

    public static IServiceCollection AddLogicConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddService(Service);
        services.AddNode<CodeReaction>();
        services.AddNode<DelayReaction>();
        services.AddNode<FormatTextReaction>();
        return services;
    }
}
