using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.Runs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>What the document promises of GET /runs and GET /stats. Needs no database.</summary>
public sealed class RunsAndStatsContractTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/runs", "200,400,401")]
    [InlineData("/stats", "200,401")]
    public async Task The_route_is_documented_with_its_status_codes(string path, string statusCodes)
    {
        var operation = (await DocumentAsync())["paths"]![path]!["get"]!;

        Assert.Equal(statusCodes.Split(','), operation["responses"]!.AsObject().Select(r => r.Key).Order());
    }

    [Fact]
    public async Task The_run_list_documents_its_four_optional_query_parameters()
    {
        var document = await DocumentAsync();
        var parameters = document["paths"]!["/runs"]!["get"]!["parameters"]!.AsArray().ToDictionary(p => (string)p!["name"]!, p => p!);

        Assert.Equal(["areaId", "cursor", "limit", "status"], parameters.Keys.Order(StringComparer.Ordinal));
        Assert.All(parameters.Values, p =>
        {
            Assert.Equal("query", (string?)p["in"]);
            Assert.NotEqual(true, (bool?)p["required"]);
            Assert.False(string.IsNullOrWhiteSpace((string?)p["description"]));
        });
        Assert.Equal("uuid", (string?)parameters["areaId"]["schema"]!["format"]);
        Assert.Equal("integer", (string?)parameters["limit"]["schema"]!["type"]);
        Assert.Equal(["queued", "running", "waiting_retry", "succeeded", "failed", "dead_letter"],
            parameters["status"]["schema"]!["enum"]!.AsArray().Select(s => (string?)s));
        Assert.Null(document["paths"]!["/stats"]!["get"]!["parameters"]);
    }

    [Theory]
    [InlineData("RunSummary", "areaId,areaName,branch,createdAt,durationMs,errorCode,eventKey,finishedAt,id,nextAttemptAt,status,steps")]
    [InlineData("RunPage", "items,nextCursor")]
    [InlineData("StatsResponse", "failedRuns,runsPerDay,succeededRuns,successRate,totalRuns")]
    [InlineData("RunDay", "date,failed,succeeded,total")]
    public async Task The_schema_has_exactly_these_fields(string schema, string fields)
    {
        var properties = (await DocumentAsync())["components"]!["schemas"]![schema]!["properties"]!.AsObject();

        Assert.Equal(fields.Split(','), properties.Select(p => p.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_page_example_is_what_the_response_type_writes()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var written = JsonSerializer.Serialize(JsonSerializer.Deserialize<RunPage>(RunEndpoints.RunPageAnswer, web), web);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(RunEndpoints.RunPageAnswer), JsonNode.Parse(written)), written);
    }

    private async Task<JsonNode> DocumentAsync() =>
        JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;
}

/// <summary>GET /runs and GET /stats against a real database. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class RunsAndStatsTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    // The last second of a UTC day, so a day counted in another zone or a window off by one shows.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 23, 59, 59, TimeSpan.Zero);

    private WebApplicationFactory<Program> Host => RunHistoryTests.WithoutEngine(api.Factory);

    [Theory]
    [InlineData("/runs")]
    [InlineData("/stats")]
    public async Task Without_a_token_the_route_answers_401(string path)
    {
        using var host = Host;

        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task The_list_holds_the_runs_of_every_automation_of_the_caller_and_nobody_elses()
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);
        var first = await CreateAreaAsync(client, "First");
        var second = await CreateAreaAsync(client, "Second");
        var other = await RunHistoryTests.LoggedInAsync(host);
        var foreign = await CreateAreaAsync(other, "Foreign");
        var old = await SeedAsync(host, first, Now.AddMinutes(-3));
        var recent = await SeedAsync(host, second, Now.AddMinutes(-2));
        await SeedAsync(host, foreign, Now.AddMinutes(-1));

        var page = await PageAsync(client, "/runs");

        Assert.Equal([(recent, second, "Second"), (old, first, "First")], page.Items.Select(r => (r.Id, r.AreaId, r.AreaName)));
        Assert.Null(page.NextCursor);

        // Asking for the other user's automation by id does not open it, nor says that it exists.
        Assert.Empty((await PageAsync(client, $"/runs?areaId={foreign}")).Items);
        Assert.Empty((await PageAsync(client, $"/runs?areaId={Guid.NewGuid()}")).Items);
    }

    [Fact]
    public async Task A_run_carries_its_branch_duration_error_and_steps_in_order()
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "With a condition");
        var created = Now.AddMinutes(-5);
        var ended = await SeedAsync(host, area, created, "failed", finishedAt: created.AddMilliseconds(1250), branch: "else", errorCode: "http_500",
            steps: [("alert", "failed", 2), ("is_alice", "succeeded", 1)]);
        var running = await SeedAsync(host, area, created.AddMinutes(1), "running");
        var skewed = await SeedAsync(host, area, created.AddMinutes(2), finishedAt: created);

        var runs = (await PageAsync(client, "/runs")).Items;

        Assert.Equal([skewed, running, ended], runs.Select(r => r.Id));
        Assert.Equal(0, runs[0].DurationMs);
        Assert.Null(runs[1].Branch);
        Assert.Null(runs[1].DurationMs);
        Assert.Empty(runs[1].Steps);
        Assert.Equal(("failed", "else", 1250L, "http_500"), (runs[2].Status, runs[2].Branch, runs[2].DurationMs, runs[2].ErrorCode));
        Assert.Equal([("is_alice", "succeeded", 1), ("alert", "failed", 2)], runs[2].Steps.Select(s => (s.NodeId, s.Status, s.Attempts)));
    }

    [Fact]
    public async Task The_filters_apply_alone_and_together()
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);
        var first = await CreateAreaAsync(client, "First");
        var second = await CreateAreaAsync(client, "Second");
        var inFirst = new Dictionary<string, Guid>();
        foreach (var status in RunStatuses.All)
        {
            inFirst[status] = await SeedAsync(host, first, Now.AddMinutes(-10), status);
        }
        var failedInSecond = await SeedAsync(host, second, Now.AddMinutes(-1), "failed");

        Assert.Equal(inFirst.Values.Order(), (await PageAsync(client, $"/runs?areaId={first}")).Items.Select(r => r.Id).Order());
        Assert.Equal([failedInSecond, inFirst["failed"]], (await PageAsync(client, "/runs?status=failed")).Items.Select(r => r.Id));
        foreach (var status in RunStatuses.All)
        {
            Assert.Equal(inFirst[status], Assert.Single((await PageAsync(client, $"/runs?areaId={first}&status={status}")).Items).Id);
        }
    }

    [Fact]
    public async Task Following_the_cursor_reads_every_run_once_even_when_dates_tie_and_new_runs_arrive()
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);
        var areas = new[] { await CreateAreaAsync(client, "First"), await CreateAreaAsync(client, "Second") };
        var seeded = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            // Two instants only, so pages end between two runs of the same date; the microseconds have to survive the cursor.
            seeded.Add(await SeedAsync(host, areas[i % 2], Now.AddMinutes(-10 - (i / 4)).AddMicroseconds(3)));
        }

        var read = new List<Guid>();
        var sizes = new List<int>();
        string? cursor = null;
        do
        {
            var page = await PageAsync(client, "/runs?limit=2" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"));
            read.AddRange(page.Items.Select(r => r.Id));
            sizes.Add(page.Items.Length);
            cursor = page.NextCursor;
            await SeedAsync(host, areas[0], Now);
        }
        while (cursor is not null && sizes.Count < 10);

        Assert.Equal([2, 2, 2, 1], sizes);
        Assert.Equal(seeded.Order(), read.Order());
    }

    [Fact]
    public async Task The_limit_defaults_to_20_is_clamped_to_50_and_a_full_last_page_has_no_cursor()
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);
        var area = await CreateAreaAsync(client, "Busy");
        for (var i = 0; i < 50; i++)
        {
            await SeedAsync(host, area, Now.AddMinutes(-i));
        }

        Assert.Equal(20, (await PageAsync(client, "/runs")).Items.Length);
        Assert.Single((await PageAsync(client, "/runs?limit=0")).Items);
        var exact = await PageAsync(client, "/runs?limit=1000");
        Assert.Equal(50, exact.Items.Length);
        Assert.Null(exact.NextCursor);

        await SeedAsync(host, area, Now.AddHours(-2));
        var clamped = await PageAsync(client, "/runs?limit=1000");
        Assert.Equal(50, clamped.Items.Length);
        Assert.NotNull(clamped.NextCursor);
    }

    [Theory]
    [InlineData("areaId=abc", "areaId:bad_format")]
    [InlineData("areaId=", "areaId:bad_format")]
    [InlineData("status=done", "status:not_allowed")]
    [InlineData("status=FAILED", "status:not_allowed")]
    [InlineData("limit=abc", "limit:invalid_limit")]
    [InlineData("cursor=abc", "cursor:bad_format")]
    [InlineData("cursor=9223372036854775807_5c1d8e4792b34d6a8f1e7a2b9c3d4e50", "cursor:bad_format")]
    [InlineData("areaId=x&status=x&limit=x&cursor=x", "areaId:bad_format,cursor:bad_format,limit:invalid_limit,status:not_allowed")]
    public async Task A_bad_query_gets_400_with_the_code_of_each_parameter(string query, string expected)
    {
        using var host = Host;
        var client = await RunHistoryTests.LoggedInAsync(host);

        var response = await client.GetAsync("/runs?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var codes = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["codes"]!.AsObject();
        Assert.Equal(expected.Split(','), codes.Select(c => $"{c.Key}:{(string?)c.Value!.AsArray().Single()}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_figures_count_the_callers_runs_by_utc_day_over_thirty_days()
    {
        using var host = At(Now);
        var client = await RunHistoryTests.LoggedInAsync(host);
        var first = await CreateAreaAsync(client, "First");
        var second = await CreateAreaAsync(client, "Second");
        var foreign = await CreateAreaAsync(await RunHistoryTests.LoggedInAsync(host), "Foreign");
        var today = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
        await SeedAsync(host, first, today);
        await SeedAsync(host, second, Now, "failed");
        await SeedAsync(host, first, today.AddHours(1), "dead_letter");
        await SeedAsync(host, first, today.AddHours(2), "queued");
        await SeedAsync(host, first, today.AddHours(2), "running");
        await SeedAsync(host, first, today.AddHours(2), "waiting_retry");
        await SeedAsync(host, first, today.AddMilliseconds(-1));
        await SeedAsync(host, foreign, today);
        // The first instant of the window, then the last one before it.
        await SeedAsync(host, second, today.AddDays(-29));
        await SeedAsync(host, second, today.AddDays(-29).AddMilliseconds(-1), "failed");

        var stats = (await client.GetFromJsonAsync<StatsResponse>("/stats"))!;

        Assert.Equal((8, 3, 2), (stats.TotalRuns, stats.SucceededRuns, stats.FailedRuns));
        Assert.Equal(0.6, stats.SuccessRate);
        Assert.Equal(Enumerable.Range(0, 30).Select(new DateOnly(2026, 11, 16).AddDays), stats.RunsPerDay.Select(d => d.Date));
        Assert.Equal(
            [
                new RunDay(new DateOnly(2026, 11, 16), 1, 1, 0),
                new RunDay(new DateOnly(2026, 12, 14), 1, 1, 0),
                new RunDay(new DateOnly(2026, 12, 15), 6, 1, 2),
            ],
            stats.RunsPerDay.Where(d => d.Total > 0));
    }

    [Fact]
    public async Task Without_an_ended_run_the_success_rate_is_null_and_not_zero()
    {
        using var host = At(Now);
        var client = await RunHistoryTests.LoggedInAsync(host);
        await SeedAsync(host, await CreateAreaAsync(client, "Waiting"), Now, "queued");

        var body = JsonNode.Parse(await client.GetStringAsync("/stats"))!.AsObject();

        Assert.True(body.ContainsKey("successRate"));
        Assert.Null(body["successRate"]);
        Assert.Equal((1, 0, 0), ((int)body["totalRuns"]!, (int)body["succeededRuns"]!, (int)body["failedRuns"]!));
    }

    private WebApplicationFactory<Program> At(DateTimeOffset now) =>
        Host.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new TestClock(now))));

    private static async Task<RunPage> PageAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<RunPage>(path))!;

    private static async Task<Guid> CreateAreaAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest(name, RunHistoryTests.NotifyingWorkflow));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AreaResponse>())!.Id;
    }

    // One run as the worker leaves it. The steps are given last first, to prove the list sorts them.
    private static async Task<Guid> SeedAsync(
        WebApplicationFactory<Program> host,
        Guid areaId,
        DateTimeOffset createdAt,
        string status = "succeeded",
        DateTimeOffset? finishedAt = null,
        string? branch = null,
        string? errorCode = null,
        params (string NodeId, string Status, int Attempts)[] steps)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var run = new Run
        {
            Id = Guid.NewGuid(),
            AreaId = areaId,
            EventKey = "poll:test",
            DefinitionSnapshot = RunHistoryTests.NotifyingWorkflow,
            TriggerOutput = JsonDocument.Parse("{}").RootElement,
            Status = status,
            Branch = branch,
            ErrorCode = errorCode,
            CreatedAt = createdAt,
            FinishedAt = finishedAt,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        db.RunSteps.AddRange(steps.Select((s, i) => new RunStep
        {
            RunId = run.Id,
            NodeId = s.NodeId,
            NodeType = "test.node",
            Status = s.Status,
            Attempts = s.Attempts,
            IdempotencyKey = $"{run.Id}:{s.NodeId}",
            StartedAt = createdAt.AddSeconds(steps.Length - i),
        }));
        await db.SaveChangesAsync();
        return run.Id;
    }
}
