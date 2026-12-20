using Microsoft.Extensions.DependencyInjection;

namespace Area.Abstractions;

/// <summary>What a connector calls in its AddXxxConnector() method. No assembly scanning, no plugin loading.</summary>
public static class ConnectorRegistration
{
    public static IServiceCollection AddService(this IServiceCollection services, ServiceInfo service)
    {
        services.AddSingleton(service);
        return services;
    }

    /// <summary>Says the nodes of this service fall back to a credential of the deployment.</summary>
    public static IServiceCollection AddDeploymentCredential(this IServiceCollection services, string serviceId)
    {
        services.AddSingleton(new DeploymentCredential(serviceId));
        return services;
    }

    public static IServiceCollection AddNode<TNode>(this IServiceCollection services)
        where TNode : class, INodeType
    {
        services.AddSingleton<INodeType, TNode>();
        return services;
    }
}
