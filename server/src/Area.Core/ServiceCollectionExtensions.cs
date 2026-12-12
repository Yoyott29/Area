using Area.Core.Catalog;
using Area.Core.Registry;
using Area.Core.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAreaCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<INodeRegistry, NodeRegistry>();
        services.AddSingleton<AboutCatalog>();
        services.AddSingleton<WorkflowValidator>();
        return services;
    }
}
