using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Timer;

public static class TimerConnector
{
    public static IServiceCollection AddTimerConnector(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddService(new ServiceInfo("timer", "Timer", AuthKind.None)
        {
            Category = ServiceCategories.Time,
            Color = "#F59E0B",
            Icon = null,
            Description = "Déclenche une automatisation à heure fixe, chaque jour, chaque semaine ou à intervalle régulier.",
        });
        services.AddNode<EveryXMinutesTrigger>();
        services.AddNode<DailyAtTrigger>();
        services.AddNode<WeeklyOnTrigger>();
        services.AddNode<OnDateTrigger>();
        return services;
    }
}
