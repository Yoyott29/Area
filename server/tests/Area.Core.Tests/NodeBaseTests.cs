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
    [InlineData("""{ }""", "text")]
    [InlineData("""{ "text": "a text far longer than twenty" }""", "text")]
    [InlineData("""{ "text": "hi", "tag": "NOT LOWER" }""", "tag")]
    public void Invalid_parameters_report_the_snake_case_key(string json, string path)
    {
        var error = Assert.Single(new EchoReaction().Validate(Json(json)));

        Assert.Equal(path, error.Path);
    }

    [Fact]
    public void A_wrong_json_type_is_an_error_not_a_crash()
    {
        Assert.NotEmpty(new EchoReaction().Validate(Json("""{ "text": 42 }""")));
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
    }
}
