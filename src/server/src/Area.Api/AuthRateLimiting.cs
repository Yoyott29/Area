using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.RateLimiting;

namespace Area.Api;

/// <summary>What the sign-in limiter is configured with. The defaults apply when a key is absent or blank.</summary>
/// <param name="PermitLimit">Requests one address may make to one authentication endpoint per window.</param>
/// <param name="Window">Length of the fixed window.</param>
/// <param name="TrustForwardedFor">Read the client address from X-Forwarded-For instead of the connection.</param>
public sealed record AuthRateLimitOptions(int PermitLimit, TimeSpan Window, bool TrustForwardedFor)
{
    // Ten a minute: a person who mistypes a password stays far below it, while a guessing script is held
    // to 600 attempts an hour per address.
    public const int DefaultPermitLimit = 10;

    public const int DefaultWindowSeconds = 60;

    /// <summary>Reads the three keys of <see cref="AuthRateLimiting"/>; a value that cannot be used stops the start.</summary>
    public static AuthRateLimitOptions From(IConfiguration configuration) => new(
        ReadWholeNumber(configuration, AuthRateLimiting.PermitLimitKey, DefaultPermitLimit),
        TimeSpan.FromSeconds(ReadWholeNumber(configuration, AuthRateLimiting.WindowSecondsKey, DefaultWindowSeconds)),
        ReadFlag(configuration, AuthRateLimiting.TrustForwardedForKey));

    private static int ReadWholeNumber(IConfiguration configuration, string key, int fallback)
    {
        var text = configuration[key];
        if (string.IsNullOrWhiteSpace(text))
        {
            return fallback;
        }
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1)
        {
            throw new InvalidOperationException($"{key} must be a whole number of at least 1, but is '{text}'.");
        }
        return value;
    }

    private static bool ReadFlag(IConfiguration configuration, string key)
    {
        var text = configuration[key];
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        if (!bool.TryParse(text.Trim(), out var value))
        {
            throw new InvalidOperationException($"{key} must be true or false, but is '{text}'.");
        }
        return value;
    }
}

/// <summary>
/// Rate limit of the authentication endpoints (login, register and the three OpenID Connect steps that
/// sign a user in): a fixed window per client address and per endpoint. Everything else is untouched.
/// </summary>
public static class AuthRateLimiting
{
    /// <summary>The policy name the authentication endpoints are marked with.</summary>
    public const string PolicyName = "auth";

    /// <summary>The stable code of the 429 answer, in the "code" extension the other problems use.</summary>
    public const string RateLimitedCode = "rate_limited";

    // Env vars: RateLimiting__Auth__PermitLimit, RateLimiting__Auth__WindowSeconds, RateLimiting__TrustForwardedFor.
    public const string PermitLimitKey = "RateLimiting:Auth:PermitLimit";

    public const string WindowSecondsKey = "RateLimiting:Auth:WindowSeconds";

    // Off unless the API sits behind a proxy that sets X-Forwarded-For: a client could otherwise write its own.
    public const string TrustForwardedForKey = "RateLimiting:TrustForwardedFor";

    private const string ForwardedForHeader = "X-Forwarded-For";

    private const string UnknownClient = "unknown";

    public static IServiceCollection AddAreaRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = AuthRateLimitOptions.From(configuration);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(PolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{RouteOf(context)}|{ClientKey(context, limits.TrustForwardedFor)}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.PermitLimit,
                    Window = limits.Window,
                    QueueLimit = 0,
                }));
            options.OnRejected = (rejected, _) => Reject(rejected, limits);
        });
        return services;
    }

    /// <summary>
    /// Who the request counts against. The connection address by default. With <paramref name="trustForwardedFor"/>
    /// it is the last entry of X-Forwarded-For, the one the proxy in front of the API appended: the entries to
    /// its left are whatever the client wrote. An entry that is not an address falls back to the connection.
    /// An IPv6 address counts as its /64, since one subscriber holds a whole /64 and could otherwise rotate it.
    /// </summary>
    public static string ClientKey(HttpContext context, bool trustForwardedFor)
    {
        var address = trustForwardedFor ? ForwardedClient(context) : null;
        address ??= context.Connection.RemoteIpAddress;
        return address is null ? UnknownClient : Normalize(address);
    }

    private static IPAddress? ForwardedClient(HttpContext context)
    {
        var last = string.Join(',', context.Request.Headers[ForwardedForHeader].ToArray())
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();
        return IPAddress.TryParse(last, out var address) ? address : null;
    }

    private static string Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4().ToString();
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }

    // One bucket per endpoint, so the three steps of an OpenID Connect sign-in do not eat the login budget.
    private static string RouteOf(HttpContext context) =>
        (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "";

    private static async ValueTask Reject(OnRejectedContext rejected, AuthRateLimitOptions limits)
    {
        var seconds = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : (int)limits.Window.TotalSeconds;
        rejected.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        await OidcEndpoints.Problem(
                StatusCodes.Status429TooManyRequests,
                RateLimitedCode,
                $"Too many attempts. Try again in {seconds} seconds.")
            .ExecuteAsync(rejected.HttpContext);
    }
}
