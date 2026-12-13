using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Engine.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Area.Engine.Tests;

/// <summary>
/// A run worker wired to a fake github.issue_opened trigger and fakes of every reaction type the
/// demo workflows use, so tests can run the shipped definitions end to end without a database.
/// </summary>
public abstract class ReactionHarness
{
    protected static readonly Guid AreaId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    protected FakeRunQueue Queue { get; } = new();
    protected FakeReaction Discord { get; } = Echo("discord.send_message", "content", "message_id");
    protected FakeReaction Gmail { get; } = Echo("gmail.send_mail", "subject", "message_id");
    protected FakeReaction Drive { get; } = new("drive.save_file", ctx => new JsonObject { ["file_url"] = "https://drive/" + ctx.Parameters.GetProperty("file_name").GetString() });
    protected FakeReaction Calendar { get; } = Echo("calendar.create_event", "title", "event_id");
    protected FakeReaction Broken { get; } = new("drive.broken", _ => throw new PermanentNodeException("no_access", "The token was revoked."));

    /// <summary>More node types for one test, registered next to the fakes above.</summary>
    protected List<INodeType> ExtraNodes { get; } = [];

    /// <summary>The labels of every polled issue; the demos branch on "bug", case-insensitively.</summary>
    protected string[] Labels { get; set; } = ["Bug", "ui"];

    /// <summary>The keys of the events the poll returns, all unseen, the first acted on; issue numbers start at 7.</summary>
    protected string[] Keys { get; set; } = ["issue-7"];

    /// <summary>One worker pass on a fresh github.issue_opened trigger, which it returns.</summary>
    protected async Task<FakeTrigger> PassAsync()
    {
        var trigger = new FakeTrigger("github.issue_opened", (_, _) => Task.FromResult(new PollResult(
            Keys.Select((key, i) => new TriggerEvent(key, Issue(7 + i))).ToList(), null)));
        Queue.NewKeys = [.. Keys.Take(1)]; // the real queue reports the one event the run acts on

        var registry = new FakeRegistry([trigger, Discord, Gmail, Drive, Calendar, Broken, .. ExtraNodes]);
        var services = new ServiceCollection().AddSingleton<IRunQueue>(Queue).BuildServiceProvider();
        var worker = new RunWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            registry,
            new ManualClock(Now),
            Options.Create(new EngineOptions()),
            NullLogger<RunWorker>.Instance);

        Assert.True(await worker.PassAsync(CancellationToken.None));
        return trigger;
    }

    private object Issue(int number) => new
    {
        number,
        title = "Crash on save",
        body = "Steps to reproduce",
        url = $"https://gh/{number}",
        author = "ann",
        labels = Labels,
        created_at = "2026-12-07T09:00:00Z",
    };

    private static FakeReaction Echo(string type, string parameter, string output) =>
        new(type, ctx => new JsonObject { [output] = type + ":" + ctx.Parameters.GetProperty(parameter).GetString() });
}
