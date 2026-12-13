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

    // Each case changes one thing in the valid workflow and expects an error on that field, with its stable code.
    [Theory]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "definition.schemaVersion", "unsupported_schema_version")]
    [InlineData("\"id\": \"trigger\"", "\"id\": \"start\"", "definition.trigger.id", "not_allowed")]
    [InlineData("\"fake.tick\"", "\"github.issue_opened\"", "definition.trigger.type", "unknown_node_type")]
    [InlineData("\"fake.tick\"", "\"fake.echo\"", "definition.trigger.type", "not_allowed")]
    [InlineData("\"every\": 5", "\"every\": 500", "definition.trigger.params.every", "out_of_range")]
    [InlineData("\"every\": 5", "\"other\": 5", "definition.trigger.params.every", "missing_field")]
    [InlineData("\"text\": \"hello\"", "\"text\": 42", "definition.steps[0].params.text", "invalid_json")]
    [InlineData("\"text\": \"hello\"", "\"text\": \"\"", "definition.steps[0].params.text", "empty_value")]
    [InlineData("\"text\": \"hello\"", "\"text\": \"hello\", \"tag\": \"UP\"", "definition.steps[0].params.tag", "bad_format")]
    [InlineData("\"id\": \"loud\"", "\"id\": \"first\"", "definition.then[0].id", "duplicate_node_id")]
    [InlineData("\"id\": \"loud\"", "\"id\": \"\"", "definition.then[0].id", "empty_value")]
    [InlineData("\"core.condition\"", "\"core.switch\"", "definition.condition.type", "not_allowed")]
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"title\"", "definition.condition.params.left", "invalid_reference")]
    [InlineData("\"operator\": \"contains\"", "\"operator\": \"like\"", "definition.condition.params.operator", "not_allowed")]
    [InlineData("\"right\": \"urgent\"", "\"other\": \"urgent\"", "definition.condition.params.right", "missing_field")]
    [InlineData("\"else\": []", "\"else\": {}", "definition.else", "bad_format")]
    [InlineData("\"params\": { \"every\": 5 }", "\"params\": 5", "definition.trigger.params", "invalid_params")]
    public void Rejects_an_invalid_workflow(string oldText, string newText, string errorPath, string code)
    {
        var errors = Validate(Valid.Replace(oldText, newText));

        Assert.Contains(errors, e => e.Path == errorPath && e.Code == code);
    }

    [Fact]
    public void An_unknown_node_type_is_explained_in_french()
    {
        var error = Assert.Single(Validate(Valid.Replace("\"fake.tick\"", "\"gmail.archive\"")));

        Assert.Equal(("definition.trigger.type", "unknown_node_type"), (error.Path, error.Code));
        Assert.Equal("Le type de nœud 'gmail.archive' n'existe pas : choisissez un type publié dans about.json.", error.Message);
    }

    [Fact]
    public void Every_code_the_validator_gives_is_a_declared_one()
    {
        var broken = Valid
            .Replace("\"schemaVersion\": 1", "\"schemaVersion\": 3")
            .Replace("\"id\": \"loud\"", "\"id\": \"first\"")
            .Replace("\"operator\": \"contains\"", "\"operator\": \"like\"");

        Assert.All(Validate(broken), e => Assert.Contains(e.Code, ValidationCodes.All));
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
        Assert.Equal(("definition.steps", "empty_value"), (error.Path, error.Code));
    }

    [Fact]
    public void A_document_that_is_not_an_object_is_rejected()
    {
        var error = Assert.Single(Validate("[]"));
        Assert.Equal(("definition", "bad_format"), (error.Path, error.Code));
    }

    private static List<ValidationError> Validate(string json) =>
        Validator.Validate(JsonDocument.Parse(json).RootElement);
}
