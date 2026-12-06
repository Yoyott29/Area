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
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Database"] = "Host=db;Database=area" })
            .Build();

        Assert.True(configuration.HasAreaData());

        var services = new ServiceCollection().AddAreaData(configuration);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(DbContextOptions<AreaDb>));
    }
}
