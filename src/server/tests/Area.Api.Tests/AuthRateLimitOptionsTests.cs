using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Area.Api.Tests;

/// <summary>The limiter's settings and the address a request is counted against: no database, no host.</summary>
public sealed class AuthRateLimitOptionsTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => KeyValuePair.Create(s.Key, s.Value)))
            .Build();

    private static HttpContext Request(string? remote, string? forwardedFor = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = remote is null ? null : IPAddress.Parse(remote);
        if (forwardedFor is not null)
        {
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        }
        return context;
    }

    [Fact]
    public void Nothing_configured_gives_ten_per_minute_and_ignores_the_proxy_header()
    {
        var options = AuthRateLimitOptions.From(Config());

        Assert.Equal(new AuthRateLimitOptions(10, TimeSpan.FromSeconds(60), false), options);
    }

    [Fact]
    public void Blank_values_count_as_absent_because_compose_passes_every_variable_even_when_empty()
    {
        var options = AuthRateLimitOptions.From(Config(
            (AuthRateLimiting.PermitLimitKey, ""),
            (AuthRateLimiting.WindowSecondsKey, "  "),
            (AuthRateLimiting.TrustForwardedForKey, "")));

        Assert.Equal(new AuthRateLimitOptions(10, TimeSpan.FromSeconds(60), false), options);
    }

    [Fact]
    public void The_three_settings_are_read()
    {
        var options = AuthRateLimitOptions.From(Config(
            (AuthRateLimiting.PermitLimitKey, "5"),
            (AuthRateLimiting.WindowSecondsKey, "30"),
            (AuthRateLimiting.TrustForwardedForKey, "true")));

        Assert.Equal(new AuthRateLimitOptions(5, TimeSpan.FromSeconds(30), true), options);
    }

    [Theory]
    [InlineData(AuthRateLimiting.PermitLimitKey, "0")]
    [InlineData(AuthRateLimiting.PermitLimitKey, "-3")]
    [InlineData(AuthRateLimiting.PermitLimitKey, "ten")]
    [InlineData(AuthRateLimiting.PermitLimitKey, "2.5")]
    [InlineData(AuthRateLimiting.WindowSecondsKey, "0")]
    [InlineData(AuthRateLimiting.WindowSecondsKey, "a minute")]
    [InlineData(AuthRateLimiting.TrustForwardedForKey, "yes")]
    public void A_value_that_cannot_be_used_stops_the_start_and_names_the_setting_and_the_value(string key, string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AuthRateLimitOptions.From(Config((key, value))));

        Assert.Contains(key, error.Message);
        Assert.Contains($"'{value}'", error.Message);
    }

    [Fact]
    public void The_connection_address_counts_and_a_forwarded_header_is_not_read_by_default()
    {
        var key = AuthRateLimiting.ClientKey(Request("192.0.2.7", forwardedFor: "198.51.100.1"), trustForwardedFor: false);

        Assert.Equal("192.0.2.7", key);
    }

    [Fact]
    public void With_the_header_trusted_the_last_entry_counts()
    {
        var key = AuthRateLimiting.ClientKey(
            Request("10.0.0.2", forwardedFor: "198.51.100.1, 203.0.113.9"), trustForwardedFor: true);

        Assert.Equal("203.0.113.9", key);
    }

    [Fact]
    public void Several_header_lines_count_as_one_list()
    {
        var context = Request("10.0.0.2");
        context.Request.Headers.Append("X-Forwarded-For", "198.51.100.1");
        context.Request.Headers.Append("X-Forwarded-For", "203.0.113.9");

        Assert.Equal("203.0.113.9", AuthRateLimiting.ClientKey(context, trustForwardedFor: true));
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("203.0.113.9, unknown")]
    [InlineData("")]
    public void A_header_that_does_not_end_in_an_address_falls_back_to_the_connection_never_to_an_earlier_entry(string header)
    {
        var key = AuthRateLimiting.ClientKey(Request("10.0.0.2", forwardedFor: header), trustForwardedFor: true);

        Assert.Equal("10.0.0.2", key);
    }

    [Fact]
    public void A_request_without_any_address_shares_one_bucket()
    {
        Assert.Equal("unknown", AuthRateLimiting.ClientKey(Request(null), trustForwardedFor: false));
        Assert.Equal("unknown", AuthRateLimiting.ClientKey(Request(null, forwardedFor: "nonsense"), trustForwardedFor: true));
    }

    [Fact]
    public void An_ipv6_client_counts_as_its_64_so_rotating_the_low_bits_does_not_escape()
    {
        var first = AuthRateLimiting.ClientKey(Request("2001:db8:1:2::1"), trustForwardedFor: false);
        var sameSubnet = AuthRateLimiting.ClientKey(Request("2001:db8:1:2:aaaa:bbbb:cccc:dddd"), trustForwardedFor: false);
        var otherSubnet = AuthRateLimiting.ClientKey(Request("2001:db8:1:3::1"), trustForwardedFor: false);

        Assert.Equal(first, sameSubnet);
        Assert.NotEqual(first, otherSubnet);
    }

    [Fact]
    public void An_ipv4_address_is_the_same_bucket_whether_the_socket_is_dual_stack_or_not()
    {
        var plain = AuthRateLimiting.ClientKey(Request("192.0.2.7"), trustForwardedFor: false);
        var mapped = AuthRateLimiting.ClientKey(Request("::ffff:192.0.2.7"), trustForwardedFor: false);

        Assert.Equal(plain, mapped);
    }
}
