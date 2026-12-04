using Area.Core.Catalog;

namespace Area.Core.Tests;

public class SchemasTests
{
    [Fact]
    public void Parameter_schema_carries_the_data_annotations()
    {
        var schema = Schemas.Parameters(typeof(EchoParams));

        Assert.Equal("object", (string?)schema["type"]);
        Assert.Equal(["text"], schema["required"]!.AsArray().Select(n => (string?)n));
        Assert.Equal("Text to echo", (string?)schema["properties"]!["text"]!["description"]);
        Assert.Equal(20, (int?)schema["properties"]!["text"]!["maxLength"]);
        Assert.Equal("^[a-z]+$", (string?)schema["properties"]!["tag"]!["pattern"]);
    }

    [Fact]
    public void Outputs_list_keys_types_and_descriptions()
    {
        var outputs = Schemas.Outputs(typeof(EchoOutput));

        Assert.Equal(
            [new OutputDoc("echoed_text", "string", "The echoed text"), new OutputDoc("labels", "array<string>", null)],
            outputs);
    }
}
