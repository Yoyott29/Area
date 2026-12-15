using System.Collections.Concurrent;
using Area.Infrastructure.OAuth;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

// Asks whether the token endpoint of every configured OAuth2 / OpenID Connect provider answers. It goes
// through the same OAuthTokenClient as the flows, so one HttpClient stays in charge of the provider
// traffic. A provider that is away only costs sign-in and connections, so it is degraded, never down:
// the rest of the API still serves. An answer is kept for a while, so polling /health does not poll
// the provider, and the wait is capped well under the second /health owes its caller.
// Registered as a singleton under HealthOpenApi.Oidc, because the kept answers live in the instance.
public sealed class OidcHealthCheck(IServiceProvider services) : IHealthCheck
{
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, (DateTimeOffset At, bool Reachable)> _answers = new();

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var endpoints = TokenEndpoints();
        if (endpoints.Count == 0 || services.GetService<OAuthTokenClient>() is not OAuthTokenClient client)
        {
            return HealthCheckResult.Healthy(HealthOpenApi.NotConfigured);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Budget);
        var answers = await Task.WhenAll(endpoints.Select(endpoint => ReachableAsync(client, endpoint, timeout.Token, cancellationToken)));
        return answers.All(reachable => reachable)
            ? HealthCheckResult.Healthy(HealthOpenApi.Up)
            : HealthCheckResult.Degraded(HealthOpenApi.Degraded);
    }

    // Sign-in and connections often name the same provider: one probe per distinct endpoint.
    private List<string> TokenEndpoints() =>
    [
        .. (services.GetService<OAuthProviders>()?.All ?? [])
            .Concat(services.GetService<LoginProviders>()?.All ?? [])
            .Select(provider => provider.TokenEndpoint)
            .Distinct(StringComparer.Ordinal),
    ];

    private async Task<bool> ReachableAsync(OAuthTokenClient client, string endpoint, CancellationToken budget, CancellationToken caller)
    {
        var clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var now = clock.GetUtcNow();
        if (_answers.TryGetValue(endpoint, out var known) && now - known.At < Fresh)
        {
            return known.Reachable;
        }

        bool reachable;
        try
        {
            reachable = await client.IsReachableAsync(endpoint, budget);
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            // The budget ran out: the provider is too slow to count as reachable.
            reachable = false;
        }
        _answers[endpoint] = (now, reachable);
        return reachable;
    }
}
