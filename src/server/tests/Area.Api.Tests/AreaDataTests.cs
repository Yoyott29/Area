using System.Diagnostics;
using Area.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Area.Api.Tests;

/// <summary>
/// The server must start without a database (OpenAPI, about.json and the tests need none),
/// and must not pretend otherwise: the connection string is read from exactly one place.
/// </summary>
public class AreaDataTests
{
    [Fact]
    public void Without_a_connection_string_the_data_layer_stays_off()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([]).Build();

        Assert.False(configuration.HasAreaData());

        var services = new ServiceCollection().AddAreaData(configuration);
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(DbContextOptions<AreaDb>));
    }

    [Fact]
    public async Task Applying_migrations_without_a_database_reports_it_rather_than_failing()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        using var provider = new ServiceCollection().AddAreaData(configuration).BuildServiceProvider();

        Assert.False(await provider.ApplyAreaMigrationsAsync(NullLogger.Instance));
    }

    [Fact]
    public void The_connection_string_is_read_from_the_name_compose_sets()
    {
        // docker compose exports ConnectionStrings__Database; the configuration provider turns
        // that into ConnectionStrings:Database. One spelling for compose, the health endpoint
        // and the app, so a live database can never be reported as "not configured".
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = "Host=db;Database=area",
                [TokenProtector.KeyConfigKey] = ApiDatabaseFixture.TestKey,
            })
            .Build();

        Assert.True(configuration.HasAreaData());

        var services = new ServiceCollection().AddAreaData(configuration);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(DbContextOptions<AreaDb>));
    }

    [Fact]
    public async Task A_configured_connection_string_can_decline_the_startup_migration()
    {
        // A connection string names a database, it does not say who owns its schema. A test host
        // describes a dependency it never intends to reach, and so does an operator whose database
        // is migrated elsewhere; both need the server to start instead of spending the whole retry
        // budget on a host it was never meant to migrate.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = "Host=localhost;Database=area",
                [TokenProtector.KeyConfigKey] = ApiDatabaseFixture.TestKey,
                [ServiceCollectionExtensions.MigrateAtStartupKey] = "false",
            }).Build();
        using var provider = new ServiceCollection().AddAreaData(configuration).BuildServiceProvider();

        var started = Stopwatch.GetTimestamp();
        Assert.False(await provider.ApplyAreaMigrationsAsync(NullLogger.Instance));
        Assert.True(
            Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(5),
            "the migration was attempted anyway: the retry budget was spent on an unreachable host");
    }

    [Fact]
    public void Declining_the_startup_migration_is_the_exception_not_the_rule()
    {
        var unset = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = "Host=localhost;Database=area",
                [TokenProtector.KeyConfigKey] = ApiDatabaseFixture.TestKey,
            }).Build();
        var on = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = "Host=localhost;Database=area",
                [TokenProtector.KeyConfigKey] = ApiDatabaseFixture.TestKey,
                [ServiceCollectionExtensions.MigrateAtStartupKey] = "true",
            }).Build();

        Assert.True(RegisteredMigrateAtStartup(unset));
        Assert.True(RegisteredMigrateAtStartup(on));
    }

    private static bool RegisteredMigrateAtStartup(IConfiguration configuration)
    {
        using var provider = new ServiceCollection().AddAreaData(configuration).BuildServiceProvider();
        return provider.GetRequiredService<AreaDataOptions>().MigrateAtStartup;
    }
}
