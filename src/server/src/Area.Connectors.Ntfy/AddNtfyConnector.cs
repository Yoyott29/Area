using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Ntfy;

public static class NtfyConnector
{
    public const string DefaultServer = "https://ntfy.sh";

    /// <summary>Key of the HttpClient that talks to the configured ntfy server.</summary>
    public const string HttpClientKey = "ntfy";

    /// <param name="server">NTFY_SERVER: base URL of the ntfy server. Empty or null means <see cref="DefaultServer"/>.</param>
    public static IServiceCollection AddNtfyConnector(this IServiceCollection services, string? server = null)
    {
        var baseAddress = ParseServer(server);

        // Keyed, so that no other connector can pick up a client pointed at ntfy by accident.
        services.AddKeyedSingleton(HttpClientKey, (_, _) => new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            BaseAddress = baseAddress,
            Timeout = TimeSpan.FromSeconds(10),
        });
        services.AddService(NtfyService.Info);
        services.AddNode<SendNotificationReaction>();
        services.AddNode<SendPriorityNotificationReaction>();
        return services;
    }

    /// <summary>The trailing slash matters: a relative topic only keeps a server path ("/ntfy") if the base ends with one.</summary>
    private static Uri ParseServer(string? server)
    {
        var text = string.IsNullOrWhiteSpace(server) ? DefaultServer : server.Trim();
        if (!Uri.TryCreate(text.TrimEnd('/') + "/", UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.UserInfo.Length > 0)
        {
            // The value is deliberately not echoed: a misconfigured URL may carry credentials.
            throw new InvalidOperationException("NTFY_SERVER must be an absolute http(s) URL without credentials.");
        }
        return uri;
    }
}
