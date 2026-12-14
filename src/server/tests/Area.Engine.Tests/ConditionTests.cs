using System.Text.Json;
using Area.Abstractions;
using Area.Engine.Runs;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>The ten operators of core.condition, applied to a resolved left value.</summary>
public sealed class ConditionTests
{
    [Theory]
    [InlineData("equals", "\"Bug\"", "\"bug\"", true)]
    [InlineData("equals", "\"bug\"", "\"bugs\"", false)]
    [InlineData("equals", "42", "42.0", true)]
    [InlineData("equals", "true", "true", true)]
    [InlineData("equals", "true", "false", false)]
    [InlineData("equals", "null", "\"x\"", false)]
    [InlineData("not_equals", "\"open\"", "\"closed\"", true)]
    [InlineData("not_equals", "\"open\"", "\"OPEN\"", false)]
    [InlineData("not_equals", "null", "\"x\"", true)]
    [InlineData("contains", "[\"bug\",\"ui\"]", "\"bug\"", true)]
    [InlineData("contains", "[\"Bug\"]", "\"bug\"", true)]
    [InlineData("contains", "[\"debug\"]", "\"bug\"", false)]
    [InlineData("contains", "[]", "\"bug\"", false)]
    [InlineData("contains", "[1,\"2\",3]", "2", false)]
    [InlineData("contains", "[1,\"2\",3]", "3", true)]
    [InlineData("contains", "\"Prod is DOWN\"", "\"down\"", true)]
    [InlineData("contains", "null", "\"x\"", false)]
    [InlineData("not_contains", "[\"question\"]", "\"bug\"", true)]
    [InlineData("not_contains", "[\"bug\"]", "\"bug\"", false)]
    [InlineData("not_contains", "\"all good\"", "\"down\"", true)]
    [InlineData("starts_with", "\"URGENT: disk\"", "\"urgent\"", true)]
    [InlineData("starts_with", "\"disk URGENT\"", "\"urgent\"", false)]
    [InlineData("ends_with", "\"report.MD\"", "\".md\"", true)]
    [InlineData("ends_with", "\"report.txt\"", "\".md\"", false)]
    [InlineData("greater_than", "42", "41", true)]
    [InlineData("greater_than", "42", "42", false)]
    [InlineData("greater_than", "2.5", "-1", true)]
    [InlineData("less_than", "7", "10", true)]
    [InlineData("less_than", "10", "7", false)]
    public void An_operator_with_a_right_value(string op, string left, string right, bool expected)
    {
        Assert.Equal(expected, Make(op, Json(right)).Test(Json(left)));
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("\"\"", true)]
    [InlineData("[]", true)]
    [InlineData("{}", true)]
    [InlineData("\" \"", false)]
    [InlineData("[\"bug\"]", false)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    public void Is_empty_and_is_not_empty_need_no_right(string left, bool empty)
    {
        Assert.Equal(empty, Make("is_empty", null).Test(Json(left)));
        Assert.Equal(!empty, Make("is_not_empty", null).Test(Json(left)));
    }

    [Theory]
    [InlineData("greater_than", "\"10\"", "5")]
    [InlineData("less_than", "5", "\"10\"")]
    [InlineData("less_than", "null", "3")]
    [InlineData("greater_than", "[1]", "0")]
    [InlineData("equals", "42", "\"42\"")]
    [InlineData("not_equals", "[\"bug\"]", "\"bug\"")]
    [InlineData("contains", "42", "\"4\"")]
    [InlineData("contains", "\"abc\"", "1")]
    [InlineData("starts_with", "42", "\"4\"")]
    [InlineData("ends_with", "\"abc\"", "true")]
    public void Comparing_mismatched_types_is_a_permanent_error_naming_the_operator(string op, string left, string right)
    {
        var error = Assert.Throws<PermanentNodeException>(() => Make(op, Json(right)).Test(Json(left)));

        Assert.Equal("invalid_condition", error.Code);
        Assert.Contains($"'{op}'", error.Message);
    }

    [Fact]
    public void The_operators_are_exactly_the_enum_of_the_published_schema()
    {
        var schema = Load(Schema);
        var published = schema.GetProperty("$defs").GetProperty("condition").GetProperty("properties")
            .GetProperty("params").GetProperty("properties").GetProperty("operator").GetProperty("enum")
            .EnumerateArray().Select(op => op.GetString()!);

        Assert.Equal(published, ConditionOperators.Names);
    }

    private static Condition Make(string op, JsonElement? right) => new("c", "{{trigger.value}}", op, right);
}
