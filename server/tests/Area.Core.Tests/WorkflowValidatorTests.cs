using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Area.Core.Workflows;

namespace Area.Core.Tests;

public class WorkflowValidatorTests
{
    private static readonly WorkflowValidator Validator = new(new NodeRegistry(
        [new ServiceInfo("fake", "Fake", AuthKind.None)],
        [new TickTrigger(), new EchoReaction()]));

    // A valid workflow: trigger, one step, a condition and its two branches.
    private const string Valid = """
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "fake.tick", "params": { "every": 5 } },
          "steps": [ { "id": "first", "type": "fake.echo", "params": { "text": "hello" } } ],
          "condition": { "id": "urgent", "type": "core.condition",
                         "params": { "left": "{{ trigger.title }}", "operator": "contains", "right": "urgent" } },
          "then": [ { "id": "loud", "type": "fake.echo", "params": { "text": "URGENT" } } ],
          "else": []
        }
        """;

    [Fact]
    public void Accepts_a_valid_workflow()
    {
        Assert.Empty(Validate(Valid));
    }

    [Fact]
    public void Accepts_a_workflow_without_a_condition()
    {
        var json = """
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "fake.tick", "params": { "every": 5 } },
              "steps": [ { "id": "first", "type": "fake.echo", "params": { "text": "hello" } } ]
            }
            """;

        Assert.Empty(Validate(json));
    }

    [Fact]
    public void A_param_with_a_reference_is_not_checked_at_save()
    {
        // Longer than the 20 characters of EchoParams.Text, but the real value only exists at run time.
        var json = Valid.Replace("\"hello\"", "\"{{ trigger.title }} is new\"");

        Assert.Empty(Validate(json));
    }

    // Each case changes one thing in the valid workflow and expects an error on that field.
    [Theory]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "definition.schemaVersion")]
    [InlineData("\"id\": \"trigger\"", "\"id\": \"start\"", "definition.trigger.id")]
    [InlineData("\"fake.tick\"", "\"github.issue_opened\"", "definition.trigger.type")]
    [InlineData("\"fake.tick\"", "\"fake.echo\"", "definition.trigger.type")]
    [InlineData("\"every\": 5", "\"every\": 500", "definition.trigger.params.every")]
    [InlineData("\"text\": \"hello\"", "\"text\": 42", "definition.steps[0].params.text")]
    [InlineData("\"id\": \"loud\"", "\"id\": \"first\"", "definition.then[0].id")]
    [InlineData("\"core.condition\"", "\"core.switch\"", "definition.condition.type")]
    [InlineData("\"operator\": \"contains\"", "\"operator\": \"like\"", "definition.condition.params.operator")]
    [InlineData("\"right\": \"urgent\"", "\"other\": \"urgent\"", "definition.condition.params.right")]
    [InlineData("\"else\": []", "\"else\": {}", "definition.else")]
    public void Rejects_an_invalid_workflow(string oldText, string newText, string errorPath)
    {
        var errors = Validate(Valid.Replace(oldText, newText));

        Assert.Contains(errors, e => e.Path == errorPath);
    }

    [Fact]
    public void Without_a_condition_at_least_one_reaction_is_needed()
    {
        var json = """
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "fake.tick", "params": { "every": 5 } },
              "steps": []
            }
            """;

        var error = Assert.Single(Validate(json));
        Assert.Equal("definition.steps", error.Path);
    }

    [Fact]
    public void A_document_that_is_not_an_object_is_rejected()
    {
        var error = Assert.Single(Validate("[]"));
        Assert.Equal("definition", error.Path);
    }

    private static List<ValidationError> Validate(string json) =>
        Validator.Validate(JsonDocument.Parse(json).RootElement);
}
