using System.Text.Json;
using Area.Abstractions;

namespace Area.Core.Tests;

public class NodeBaseTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Valid_parameters_have_no_error()
    {
        Assert.Empty(new EchoReaction().Validate(Json("""{ "text": "hi", "tag": "ok" }""")));
    }

    [Theory]
    [InlineData("""{ }""", "text", "missing_field", "Le champ text est obligatoire.")]
    [InlineData("""{ "text": null }""", "text", "missing_field", "Le champ text est obligatoire.")]
    [InlineData("""{ "text": "   " }""", "text", "empty_value", "Le champ text ne peut pas être vide : saisissez une valeur.")]
    [InlineData("""{ "text": "a text far longer than twenty" }""", "text", "out_of_range", "Le champ text ne doit pas dépasser 20 caractères.")]
    [InlineData("""{ "text": "hi", "tag": "NOT LOWER" }""", "tag", "bad_format", "Le champ tag ne doit contenir que des lettres minuscules.")]
    public void Invalid_parameters_report_the_snake_case_key_a_code_and_a_french_message(
        string json, string path, string code, string message)
    {
        var error = Assert.Single(new EchoReaction().Validate(Json(json)));

        Assert.Equal((path, code, message), (error.Path, error.Code, error.Message));
    }

    [Fact]
    public void A_missing_number_is_a_missing_field_not_a_range_error()
    {
        var error = Assert.Single(new TickTrigger().Validate(Json("{}")));

        Assert.Equal(("every", "missing_field"), (error.Path, error.Code));
    }

    [Fact]
    public void A_range_error_names_the_bounds_in_french()
    {
        var error = Assert.Single(new TickTrigger().Validate(Json("""{ "every": 90 }""")));

        Assert.Equal(("every", "out_of_range"), (error.Path, error.Code));
        Assert.Equal("Le champ every doit être un nombre compris entre 1 et 60.", error.Message);
    }

    // The values a client needs to write each message again in its own language.
    [Theory]
    [InlineData("""{ }""", "missing_field", "field=text")]
    [InlineData("""{ "text": "   " }""", "empty_value", "field=text")]
    [InlineData("""{ "text": "a text far longer than twenty" }""", "out_of_range", "field=text unit=characters max=20")]
    [InlineData("""{ "text": "hi", "tag": "NOT LOWER" }""", "bad_format", "field=tag")]
    [InlineData("""{ "text": 42 }""", "invalid_json", "field=text")]
    [InlineData("""null""", "invalid_params", "")]
    public void Each_error_carries_the_params_of_its_message(string json, string code, string parameters)
    {
        var error = Assert.Single(new EchoReaction().Validate(Json(json)));

        Assert.Equal(code, error.Code);
        Assert.Equal(parameters, Flat(error.Params));
    }

    [Fact]
    public void A_range_error_carries_its_bounds_as_params()
    {
        var error = Assert.Single(new TickTrigger().Validate(Json("""{ "every": 90 }""")));

        Assert.Equal("field=every unit=number min=1 max=60", Flat(error.Params));
    }

    [Fact]
    public void A_wrong_json_type_is_an_invalid_json_error_in_french_with_its_path()
    {
        var error = Assert.Single(new EchoReaction().Validate(Json("""{ "text": 42 }""")));

        Assert.Equal(("text", "invalid_json"), (error.Path, error.Code));
        Assert.Equal(ValidationMessages.WrongJsonType, error.Message);
    }

    [Fact]
    public async Task Execute_returns_the_output_with_snake_case_keys()
    {
        var ctx = new ReactionContext(Guid.NewGuid(), "key", Json("""{ "text": "hi" }"""), new NoConnection());

        var output = await new EchoReaction().ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal("hi", (string?)output["echoed_text"]);
    }

    [Fact]
    public async Task Execute_with_invalid_parameters_is_a_permanent_failure()
    {
        var ctx = new ReactionContext(Guid.NewGuid(), "key", Json("{}"), new NoConnection());

        var e = await Assert.ThrowsAsync<PermanentNodeException>(() => new EchoReaction().ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal("invalid_params", e.Code);
        Assert.Equal("text : Le champ text est obligatoire.", e.Message);
    }

    private static string Flat(IReadOnlyDictionary<string, string>? parameters) =>
        string.Join(" ", (parameters ?? new Dictionary<string, string>()).Select(p => $"{p.Key}={p.Value}"));
}
