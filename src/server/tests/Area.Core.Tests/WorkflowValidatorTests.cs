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
    public void A_reference_to_a_declared_output_saves_and_its_value_waits_for_the_run()
    {
        // Longer than the 20 characters of EchoParams.Text, but the real value only exists at run time.
        var json = Valid.Replace("\"hello\"", "\"{{ trigger.title }} is new\"");

        Assert.Empty(Validate(json));
    }

    [Fact]
    public void A_reference_to_a_key_the_trigger_does_not_declare_is_rejected()
    {
        var json = Valid.Replace("\"hello\"", "\"{{ trigger.cle_inconnue }} is new\"");

        var error = Assert.Single(Validate(json));
        Assert.Equal(("definition.steps[0].params.text", "unknown_reference"), (error.Path, error.Code));
        Assert.Equal("La référence '{{ trigger.cle_inconnue }}' lit 'trigger.cle_inconnue', que le nœud 'trigger' ne produit pas. "
            + "Références acceptées ici : trigger.title, trigger.source.", error.Message);
    }

    // Every node, the condition included, reads the trigger, the steps before it and, in a branch,
    // the earlier reactions of that same branch.
    [Theory]
    [InlineData("\"text\": \"hello\"", "\"text\": \"{{ trigger.title }}\"")]
    [InlineData("\"text\": \"URGENT\"", "\"text\": \"{{ first.echoed_text }}\"")]
    [InlineData("\"else\": []", "\"else\": [ { \"id\": \"quiet\", \"type\": \"fake.echo\", \"params\": { \"text\": \"{{ first.labels.0 }}\" } } ]")]
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"{{first.echoed_text}}\"")]
    [InlineData("\"text\": \"hello\"", "\"text\": \"{{ trigger.source.name }}\"")]
    public void A_reference_to_an_earlier_node_on_the_same_path_saves(string oldText, string newText)
    {
        Assert.Empty(Validate(Valid.Replace(oldText, newText)));
    }

    [Fact]
    public void A_reaction_reads_the_earlier_reactions_of_its_own_branch()
    {
        var json = Valid.Replace(
            "\"then\": [ { \"id\": \"loud\", \"type\": \"fake.echo\", \"params\": { \"text\": \"URGENT\" } } ]",
            "\"then\": [ { \"id\": \"loud\", \"type\": \"fake.echo\", \"params\": { \"text\": \"URGENT\" } },"
                + " { \"id\": \"again\", \"type\": \"fake.echo\", \"params\": { \"text\": \"{{ loud.echoed_text }}\" } } ]");

        Assert.Empty(Validate(json));
    }

    [Theory]
    [InlineData("\"else\": []", "\"else\": [ { \"id\": \"quiet\", \"type\": \"fake.echo\", \"params\": { \"text\": \"{{ loud.echoed_text }}\" } } ]",
        "definition.else[0].params.text", "loud")]
    [InlineData("\"text\": \"hello\"", "\"text\": \"{{ loud.echoed_text }}\"", "definition.steps[0].params.text", "loud")]
    [InlineData("\"text\": \"URGENT\"", "\"text\": \"{{ urgent.result }}\"", "definition.then[0].params.text", "urgent")]
    [InlineData("\"text\": \"hello\"", "\"text\": \"{{ first.echoed_text }}\"", "definition.steps[0].params.text", "first")]
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"{{ loud.echoed_text }}\"", "definition.condition.params.left", "loud")]
    public void A_reference_to_a_node_that_is_not_an_ancestor_is_rejected(string oldText, string newText, string errorPath, string nodeId)
    {
        var error = Assert.Single(Validate(Valid.Replace(oldText, newText)));

        Assert.Equal((errorPath, "unknown_reference"), (error.Path, error.Code));
        Assert.Contains($"lit le nœud '{nodeId}', qui ne s'exécute pas avant celui-ci sur ce chemin.", error.Message);
    }

    [Fact]
    public void The_trigger_has_nothing_to_read()
    {
        var error = Assert.Single(Validate(Valid.Replace("\"params\": { \"every\": 5 }", "\"params\": { \"every\": \"{{ trigger.title }}\" }")));

        Assert.Equal(("definition.trigger.params.every", "unknown_reference"), (error.Path, error.Code));
        Assert.EndsWith(" Aucune donnée n'est disponible à cet endroit.", error.Message);
    }

    // The path follows the declared types: a list takes an index, a text has no key below it.
    [Theory]
    [InlineData("{{ first.labels.premier }}", "first.labels.premier")]
    [InlineData("{{ trigger.title.longueur }}", "trigger.title.longueur")]
    [InlineData("{{ trigger.cle_inconnue.title }}", "trigger.cle_inconnue")]
    public void The_error_names_the_first_path_the_declaration_does_not_have(string reference, string path)
    {
        var json = Valid.Replace("\"text\": \"URGENT\"", $"\"text\": \"{reference}\"");

        var error = Assert.Single(Validate(json));
        Assert.Equal(("definition.then[0].params.text", "unknown_reference"), (error.Path, error.Code));
        Assert.Contains($"lit '{path}'", error.Message);
    }

    [Theory]
    [InlineData("{{ trigger }}")]
    [InlineData("{{ trigger.title")]
    [InlineData("{{ Trigger.title }}")]
    [InlineData("{{ trigger..title }}")]
    [InlineData("{{ trigger.title + 1 }}")]
    public void A_badly_written_reference_is_rejected(string reference)
    {
        var json = Valid.Replace("\"text\": \"hello\"", $"\"text\": \"Issue {reference} !\"");

        var error = Assert.Single(Validate(json));
        Assert.Equal(("definition.steps[0].params.text", "invalid_reference"), (error.Path, error.Code));
        Assert.StartsWith($"La référence '{reference}", error.Message);
    }

    [Fact]
    public void A_reference_inside_a_nested_value_is_checked_under_its_own_path()
    {
        var json = Valid.Replace("\"text\": \"hello\"", "\"text\": \"hello\", \"tag\": [ \"{{ trigger.cle_inconnue }}\" ]");

        Assert.Contains(Validate(json), e => e.Path == "definition.steps[0].params.tag[0]" && e.Code == "unknown_reference");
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
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"{{ trigger.title }} !\"", "definition.condition.params.left", "invalid_reference")]
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"{{ trigger.titre }}\"", "definition.condition.params.left", "unknown_reference")]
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

    // The params let a client write the message without the French text; they are part of the contract.
    [Theory]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "definition.schemaVersion", "supported=1")]
    [InlineData("\"id\": \"trigger\"", "\"id\": \"start\"", "definition.trigger.id", "field=id allowed=trigger")]
    [InlineData("\"fake.tick\"", "\"github.issue_opened\"", "definition.trigger.type", "type=github.issue_opened")]
    [InlineData("\"fake.tick\"", "\"fake.echo\"", "definition.trigger.type", "field=type value=fake.echo")]
    [InlineData("\"every\": 5", "\"every\": 500", "definition.trigger.params.every", "field=every unit=number min=1 max=60")]
    [InlineData("\"id\": \"loud\"", "\"id\": \"first\"", "definition.then[0].id", "id=first")]
    [InlineData("\"left\": \"{{ trigger.title }}\"", "\"left\": \"title\"", "definition.condition.params.left", "field=left")]
    [InlineData("\"right\": \"urgent\"", "\"other\": \"urgent\"", "definition.condition.params.right", "field=right")]
    [InlineData("\"else\": []", "\"else\": {}", "definition.else", "field=else")]
    public void An_error_carries_the_params_of_its_message(string oldText, string newText, string errorPath, string parameters)
    {
        var errors = Validate(Valid.Replace(oldText, newText));

        var error = Assert.Single(errors, e => e.Path == errorPath);
        Assert.Equal(parameters, string.Join(" ", error.Params!.Select(p => $"{p.Key}={p.Value}")));
    }

    [Fact]
    public void An_unknown_operator_lists_the_accepted_ones()
    {
        var errors = Validate(Valid.Replace("\"operator\": \"contains\"", "\"operator\": \"like\""));

        var error = Assert.Single(errors, e => e.Path == "definition.condition.params.operator");
        Assert.Equal("operator", error.Params![ValidationParams.Field]);
        Assert.StartsWith("equals, not_equals, contains", error.Params[ValidationParams.Allowed]);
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
    public void With_a_condition_one_empty_branch_is_valid_but_no_reaction_at_all_is_not()
    {
        const string template = """
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "fake.tick", "params": { "every": 5 } },
              "steps": [],
              "condition": { "id": "check", "type": "core.condition",
                             "params": { "left": "{{ trigger.title }}", "operator": "contains", "right": "urgent" } },
              "then": THEN,
              "else": []
            }
            """;
        var reaction = """[{ "id": "loud", "type": "fake.echo", "params": { "text": "hello" } }]""";

        Assert.Empty(Validate(template.Replace("THEN", reaction)));
        var error = Assert.Single(Validate(template.Replace("THEN", "[]")));
        Assert.Equal(("definition.then", "empty_value"), (error.Path, error.Code));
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
