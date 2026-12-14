using Area.Abstractions;
using Area.Engine.Runs;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>Reading steps, condition, then and else in the published workflow format.</summary>
public sealed class ReactionPlanTests
{
    [Fact]
    public void The_mvp_demo_reads_as_no_steps_a_contains_condition_and_two_branches()
    {
        var plan = ReactionPlan.From(Load(Mvp));

        Assert.Empty(plan.Steps);
        var condition = plan.Condition!;
        Assert.Equal(("is_bug", "{{trigger.labels}}", "contains", "bug"), (condition.Id, condition.Left, condition.Operator, condition.Right!.Value.GetString()));
        Assert.Equal(["alert_discord", "mail_lead"], plan.Then.Select(r => r.Id));
        Assert.Equal(["info_discord"], plan.Else.Select(r => r.Id));
        Assert.Equal("discord.send_message", plan.Then[0].Type);
        Assert.StartsWith("[BUG] #{{trigger.number}}", plan.Then[0].Parameters.GetProperty("content").GetString());
    }

    [Fact]
    public void The_final_demo_keeps_its_four_reactions_in_order()
    {
        var plan = ReactionPlan.From(Load(Final));

        Assert.Equal(["archive", "alert_discord", "mail_lead", "triage_slot"], plan.Then.Select(r => r.Id));
        Assert.Equal(24, plan.Then[3].Parameters.GetProperty("start_in_hours").GetInt32());
    }

    [Fact]
    public void Steps_are_read_in_array_order()
    {
        var plan = ReactionPlan.From(Load(Mvp, d => d["steps"] = Node("""
            [{"id":"b_first","type":"x.y","params":{}},{"id":"a_second","type":"x.y","params":{}}]
            """)));

        Assert.Equal(["b_first", "a_second"], plan.Steps.Select(s => s.Id));
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"trigger":{"id":"trigger","type":"t.x","params":{}},"steps":[]}""")]
    [InlineData("""{"schemaVersion":1,"trigger":{"id":"trigger","type":"t.x","params":{}}}""")]
    [InlineData("""{"trigger":{"id":"trigger","type":"t.x","params":{}},"steps":null,"condition":null}""")]
    public void A_trigger_only_definition_gives_an_empty_plan(string definition)
    {
        Assert.True(ReactionPlan.From(Json(definition)).IsEmpty);
    }

    [Fact]
    public void The_two_branches_may_reuse_an_id_since_only_one_of_them_runs()
    {
        var plan = ReactionPlan.From(Load(Mvp, d => d["else"]![0]!["id"] = "alert_discord"));

        Assert.Equal("alert_discord", plan.Else[0].Id);
    }

    [Fact]
    public void A_condition_without_else_is_rejected_and_the_message_says_so()
    {
        var error = Assert.Throws<PermanentNodeException>(() => ReactionPlan.From(Load(Mvp, d => d.Remove("else"))));

        Assert.Equal("invalid_definition", error.Code);
        Assert.Contains("missing: 'else'", error.Message);
    }

    [Theory]
    [InlineData("then", "")]
    [InlineData("steps", """{"id":"alert"}""")]
    [InlineData("steps", """[{"id":"alert#2","type":"x.y","params":{}}]""")]
    [InlineData("steps", """[{"id":"Alert","type":"x.y","params":{}}]""")]
    [InlineData("steps", """[{"id":"alert","type":"x.y"}]""")]
    [InlineData("steps", """[{"id":"alert","params":{}}]""")]
    [InlineData("steps", """[{"id":"trigger","type":"x.y","params":{}}]""")]
    [InlineData("steps", """[{"id":"is_bug","type":"x.y","params":{}}]""")]
    [InlineData("steps", """[{"id":"alert_discord","type":"x.y","params":{}}]""")]
    [InlineData("condition", """{"id":"c","type":"core.filter","params":{"left":"{{trigger.labels}}","operator":"contains","right":"bug"}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"labels: {{trigger.labels}}","operator":"contains","right":"bug"}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"{{trigger}}","operator":"contains","right":"bug"}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"{{trigger.labels}}","operator":"regex","right":"bug"}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"{{trigger.labels}}","operator":"contains"}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"{{trigger.labels}}","operator":"equals","right":["bug"]}}""")]
    [InlineData("condition", """{"id":"c","type":"core.condition","params":{"left":"{{trigger.labels}}","operator":"is_empty","right":""}}""")]
    [InlineData("condition", """{"field":"title","op":"contains","value":"bug"}""")]
    public void A_part_that_breaks_the_published_shape_is_a_permanent_invalid_definition(string part, string json)
    {
        var definition = Load(Mvp, d =>
        {
            if (part == "then")
            {
                d.Remove("condition");
                d.Remove("else");
            }
            else
            {
                d[part] = Node(json);
            }
        });

        var error = Assert.Throws<PermanentNodeException>(() => ReactionPlan.From(definition));

        Assert.Equal("invalid_definition", error.Code);
    }
}
