using Area.Abstractions;

namespace Area.Connectors.Ntfy;

/// <summary>The ntfy service: no account and no OAuth, a topic name is the only address.</summary>
public static class NtfyService
{
    public static ServiceInfo Info { get; } = new("ntfy", "ntfy", AuthKind.None)
    {
        Category = ServiceCategories.Communication,
        Color = "#338574",
        Icon = "ntfy",
        Description = "Notifications push par simple sujet, sans compte : publiez ou recevez des messages.",
    };
}
