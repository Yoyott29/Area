using Area.Engine.Runs;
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
    /// The engine: the hook scheduler that queues a poll run for every area whose turn it is, and
    /// the run worker that polls it. Both need the database, so without a connection string they
    /// stay off; /health then keeps reporting the scheduler as not configured, as it does for any
    /// part of the stack that is not wired.
    /// </summary>
    public static IServiceCollection AddAreaEngine(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.HasAreaData())
        {
            return services;
        }

        services.AddEngineOptions();
        services.AddScoped<ISchedulerStore, SchedulerStore>();
        services.AddScoped<IRunQueue, RunQueue>();
        services.AddHttpClient(FailureNotifier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<FailureNotifier>();
        services.AddHostedService<HookScheduler>();
        services.AddHostedService<RunWorker>();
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
