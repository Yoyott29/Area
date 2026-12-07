using Area.Engine.Scheduling;
using Area.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Area.Engine;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// The hook scheduler. Without a database there is nothing to schedule, so it stays off,
    /// and /health keeps reporting the scheduler as not configured.
    /// </summary>
    public static IServiceCollection AddHookScheduler(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.HasAreaData())
        {
            return services;
        }

        services.AddEngineOptions();
        services.AddScoped<ISchedulerStore, SchedulerStore>();
        services.AddHostedService<HookScheduler>();
        return services;
    }

    private static void AddEngineOptions(this IServiceCollection services)
    {
        // Each engine service calls this; binding the section twice would validate it twice.
        if (services.Any(d => d.ServiceType == typeof(IConfigureOptions<EngineOptions>)))
        {
            return;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<EngineOptions>()
            .BindConfiguration(EngineOptions.Section)
            .Validate(o => o.IsValid(), "Every Engine setting must be a positive number.")
            .ValidateOnStart();
    }
}
