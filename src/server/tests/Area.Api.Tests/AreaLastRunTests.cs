using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Api.Endpoints;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Api.Tests;

/// <summary>The last run reported by GET /areas, GET /areas/{id} and PATCH /areas/{id}. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class AreaLastRunTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [],
          "else": [ { "id": "never", "type": "ntfy.send_notification", "params": { "topic": "area-tests", "message": "never sent" } } ]
        }
        """).RootElement;

    // The worker and the scheduler would take the runs these tests look at, so they stay off.
    // Every SQL command the app sends is kept in <paramref name="sql"/>.
    private WebApplicationFactory<Program> Host(SqlLog sql) => api.Factory.WithWebHostBuilder(host =>
        host.ConfigureTestServices(services =>
        {
            foreach (var loop in services.Where(d =>
                         d.ImplementationType == typeof(HookScheduler) || d.ImplementationType == typeof(RunWorker)).ToList())
            {
                services.Remove(loop);
            }

            services.AddLogging(logging => logging
                .AddProvider(sql)
                .AddFilter<SqlLog>("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Information));
        }));

    [Fact]
    public async Task An_automation_without_a_run_has_a_null_last_run_in_the_list_and_in_the_detail()
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Never ran");

        var list = JsonNode.Parse(await client.GetStringAsync("/areas"))!.AsArray();
        var detail = JsonNode.Parse(await client.GetStringAsync($"/areas/{area.Id}"))!.AsObject();

        // The properties are there, camelCase, and null: absent would read as "unknown" to a client.
        var listed = Assert.Single(list)!.AsObject();
        Assert.True(listed.ContainsKey("lastRunStatus"));
        Assert.True(listed.ContainsKey("lastRunAt"));
        Assert.Null(listed["lastRunStatus"]);
        Assert.Null(listed["lastRunAt"]);
        Assert.True(detail.ContainsKey("lastRunStatus"));
        Assert.True(detail.ContainsKey("lastRunAt"));
        Assert.Null(detail["lastRunStatus"]);
        Assert.Null(detail["lastRunAt"]);
        Assert.Null(area.LastRunStatus);
        Assert.Null(area.LastRunAt);
    }

    [Fact]
    public async Task The_last_run_is_the_most_recent_one_by_creation_date_and_each_area_gets_its_own()
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var busy = await CreateAreaAsync(client, "Busy");
        var calm = await CreateAreaAsync(client, "Calm");
        var idle = await CreateAreaAsync(client, "Idle");

        // Inserted newest first, so the insertion order cannot be what the endpoint answers with.
        await SeedRunAsync(host, busy.Id, "queued", Start.AddMinutes(30));
        await SeedRunAsync(host, busy.Id, "failed", Start.AddMinutes(10));
        await SeedRunAsync(host, busy.Id, "succeeded", Start);
        await SeedRunAsync(host, calm.Id, "succeeded", Start.AddMinutes(5));

        var list = (await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!.ToDictionary(a => a.Id);
        Assert.Equal(("queued", Start.AddMinutes(30)), (list[busy.Id].LastRunStatus, list[busy.Id].LastRunAt));
        Assert.Equal(("succeeded", Start.AddMinutes(5)), (list[calm.Id].LastRunStatus, list[calm.Id].LastRunAt));
        Assert.Null(list[idle.Id].LastRunStatus);
        Assert.Null(list[idle.Id].LastRunAt);

        var detail = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{busy.Id}"))!;
        Assert.Equal(("queued", Start.AddMinutes(30)), (detail.LastRunStatus, detail.LastRunAt));
    }

    [Fact]
    public async Task A_recent_failed_run_hides_an_older_succeeded_one()
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Flaky");
        await SeedRunAsync(host, area.Id, "succeeded", Start);
        await SeedRunAsync(host, area.Id, "failed", Start.AddHours(1));

        var listed = Assert.Single((await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!);
        var detail = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;

        Assert.Equal(("failed", Start.AddHours(1)), (listed.LastRunStatus, listed.LastRunAt));
        Assert.Equal(("failed", Start.AddHours(1)), (detail.LastRunStatus, detail.LastRunAt));
    }

    [Theory]
    [InlineData("queued")]
    [InlineData("running")]
    [InlineData("waiting_retry")]
    [InlineData("succeeded")]
    [InlineData("failed")]
    [InlineData("dead_letter")]
    public async Task Every_run_status_is_reported_as_it_is_stored(string status)
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Any status");
        await SeedRunAsync(host, area.Id, status, Start);

        Assert.Equal(status, Assert.Single((await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!).LastRunStatus);
        Assert.Equal(status, (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!.LastRunStatus);
    }

    [Fact]
    public async Task Runs_created_at_the_same_instant_give_the_same_answer_every_time()
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Tie");
        await SeedRunAsync(host, area.Id, "succeeded", Start);
        await SeedRunAsync(host, area.Id, "failed", Start);

        // The tie is broken by run id, the way the database orders it, as the run history does.
        var expected = await HighestIdStatusAsync(host, area.Id);
        var firstOfHistory = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))![0];
        Assert.Equal(expected, firstOfHistory.Status);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(expected, Assert.Single((await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!).LastRunStatus);
            Assert.Equal(expected, (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!.LastRunStatus);
        }
    }

    [Fact]
    public async Task A_user_neither_lists_nor_reads_another_users_automation_or_its_last_run()
    {
        using var host = Host(new SqlLog());
        var userA = await LoggedInAsync(host);
        var userB = await LoggedInAsync(host);
        var areaA = await CreateAreaAsync(userA, "Mine");
        var areaB = await CreateAreaAsync(userB, "Theirs");
        await SeedRunAsync(host, areaA.Id, "succeeded", Start);
        await SeedRunAsync(host, areaB.Id, "dead_letter", Start.AddHours(1));

        var body = await userA.GetStringAsync("/areas");
        var list = JsonSerializer.Deserialize<AreaSummary[]>(body, JsonSerializerOptions.Web)!;

        var mine = Assert.Single(list);
        Assert.Equal(areaA.Id, mine.Id);
        Assert.Equal(("succeeded", Start), (mine.LastRunStatus, mine.LastRunAt));
        Assert.DoesNotContain(areaB.Id.ToString(), body);
        Assert.DoesNotContain("dead_letter", body);

        var stolen = await userA.GetAsync($"/areas/{areaB.Id}");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, stolen.StatusCode);
        Assert.DoesNotContain("dead_letter", await stolen.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Switching_an_automation_off_answers_with_its_last_run_like_the_detail_does()
    {
        using var host = Host(new SqlLog());
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Paused");
        await SeedRunAsync(host, area.Id, "failed", Start);

        var patched = (await (await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(false)))
            .Content.ReadFromJsonAsync<AreaResponse>())!;

        Assert.False(patched.Enabled);
        Assert.Equal(("failed", Start), (patched.LastRunStatus, patched.LastRunAt));
    }

    [Fact]
    public async Task The_list_and_the_detail_each_cost_one_database_command_whatever_the_number_of_automations()
    {
        var sql = new SqlLog();
        using var host = Host(sql);
        var client = await LoggedInAsync(host);
        Guid last = default;
        for (var i = 0; i < 6; i++)
        {
            var area = await CreateAreaAsync(client, $"Automation {i}");
            await SeedRunAsync(host, area.Id, "succeeded", Start.AddMinutes(i));
            last = area.Id;
        }

        sql.Clear();
        var list = (await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!;
        var listCommands = sql.Commands();

        sql.Clear();
        await client.GetFromJsonAsync<AreaResponse>($"/areas/{last}");
        var detailCommands = sql.Commands();

        Assert.Equal(6, list.Length);
        Assert.All(list, a => Assert.NotNull(a.LastRunStatus));
        Assert.True(listCommands.Count == 1, "GET /areas sent:\n" + string.Join("\n---\n", listCommands));
        Assert.True(detailCommands.Count == 1, "GET /areas/{id} sent:\n" + string.Join("\n---\n", detailCommands));
        Assert.Contains("runs", listCommands[0]);
        Assert.Contains("runs", detailCommands[0]);
    }

    private static async Task<HttpClient> LoggedInAsync(WebApplicationFactory<Program> host)
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = host.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    private static async Task<AreaResponse> CreateAreaAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest(name, Workflow));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
    }

    private static async Task<Guid> SeedRunAsync(WebApplicationFactory<Program> host, Guid areaId, string status, DateTimeOffset createdAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var run = new Run
        {
            AreaId = areaId,
            EventKey = "poll:test:" + Guid.NewGuid().ToString("N"),
            DefinitionSnapshot = Workflow,
            TriggerOutput = JsonDocument.Parse("{}").RootElement,
            Status = status,
            CreatedAt = createdAt,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run.Id;
    }

    private static async Task<string> HighestIdStatusAsync(WebApplicationFactory<Program> host, Guid areaId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        return await db.Runs.Where(r => r.AreaId == areaId).OrderByDescending(r => r.Id).Select(r => r.Status).FirstAsync();
    }

    /// <summary>Keeps the text of every SQL command Entity Framework sends.</summary>
    private sealed class SqlLog : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _commands = new();

        public ILogger CreateLogger(string categoryName) => this;

        public void Clear() => _commands.Clear();

        public IReadOnlyList<string> Commands() => [.. _commands];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (message.StartsWith("Executed DbCommand", StringComparison.Ordinal))
            {
                _commands.Enqueue(message);
            }
        }

        public void Dispose()
        {
        }
    }
}
