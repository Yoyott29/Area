using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Timer;

public static class TimerConnector
{
    public static IServiceCollection AddTimerConnector(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddService(new ServiceInfo("timer", "Timer", AuthKind.None));
        services.AddNode<EveryXMinutesTrigger>();
        services.AddNode<EveryDayAtTrigger>();
        return services;
    }
}
