using System.Text.Json;
using Area.Abstractions;
using Area.Engine.Runs;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>{{ node_id.key }} resolution against the outputs of earlier nodes, in the published syntax.</summary>
public sealed class ReferencesTests
{
    private static readonly Dictionary<string, JsonElement> Outputs = new()
    {
        ["trigger"] = Json("""{"title":"Disk full","number":42,"labels":["ops","bug"],"body":null,"author":{"login":"ann"}}"""),
        ["archive"] = Json("""{"file_url":"https://drive/f1"}"""),
    };

    [Fact]
    public void A_reference_inside_text_is_replaced_by_its_text_with_or_without_spaces()
    {
        var resolved = References.Resolve(Json("""{"text":"Issue #{{ trigger.number }}: {{trigger.title}} ({{ archive.file_url }})"}"""), Outputs);

        Assert.True(JsonElement.DeepEquals(Json("""{"text":"Issue #42: Disk full (https://drive/f1)"}"""), resolved));
    }

    [Fact]
    public void A_parameter_that_is_only_a_reference_keeps_the_referenced_type()
    {
        var resolved = References.Resolve(Json("""{"n":"{{ trigger.number }}","tags":" {{ trigger.labels }}","raw":"{{trigger.labels}}","b":"{{ trigger.body }}"}"""), Outputs);

        Assert.True(JsonElement.DeepEquals(Json("""{"n":42,"tags":" [\"ops\",\"bug\"]","raw":["ops","bug"],"b":null}"""), resolved));
    }

    [Fact]
    public void A_longer_path_reads_into_objects_and_a_numeric_key_indexes_a_list()
    {
        var resolved = References.Resolve(Json("""{"who":"{{trigger.author.login}}","first":"{{ trigger.labels.1 }}"}"""), Outputs);

        Assert.True(JsonElement.DeepEquals(Json("""{"who":"ann","first":"bug"}"""), resolved));
    }

    [Fact]
    public void References_are_resolved_in_nested_objects_and_lists_and_other_values_are_kept()
    {
        var resolved = References.Resolve(Json("""{"embed":{"title":"{{ trigger.title }}","n":[1,"{{ trigger.number }}"]},"keep":true,"plain":"{{ not a ref }}"}"""), Outputs);

        Assert.True(JsonElement.DeepEquals(Json("""{"embed":{"title":"Disk full","n":[1,42]},"keep":true,"plain":"{{ not a ref }}"}"""), resolved));
    }

    [Theory]
    [InlineData("""{"x":"{{ later.title }}"}""")]
    [InlineData("""{"x":"see {{ trigger.missing }}"}""")]
    [InlineData("""{"x":"{{ trigger.labels.7 }}"}""")]
    [InlineData("""{"x":"{{ trigger.title.length }}"}""")]
    public void A_reference_to_an_unknown_node_or_key_is_a_permanent_invalid_reference(string parameters)
    {
        var error = Assert.Throws<PermanentNodeException>(() => References.Resolve(Json(parameters), Outputs));

        Assert.Equal("invalid_reference", error.Code);
    }

    [Theory]
    [InlineData("{{trigger.labels}}", true)]
    [InlineData("{{ trigger.author.login }}", true)]
    [InlineData("{{trigger}}", false)]
    [InlineData("labels: {{trigger.labels}}", false)]
    [InlineData("{{Trigger.labels}}", false)]
    public void A_condition_left_must_be_exactly_one_reference(string text, bool single)
    {
        Assert.Equal(single, References.IsSingle(text));
    }
}
