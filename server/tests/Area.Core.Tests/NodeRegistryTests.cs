using Area.Abstractions;
using Area.Core.Registry;

namespace Area.Core.Tests;

public class NodeRegistryTests
{
    private static readonly ServiceInfo Fake = new("fake", "Fake", AuthKind.None);

    [Fact]
    public void Finds_a_registered_node()
    {
        var registry = new NodeRegistry([Fake], [new EchoReaction()]);

        Assert.NotNull(registry.Find("fake.echo"));
        Assert.Single(registry.NodesOf("fake", NodeKind.Reaction));
        Assert.Empty(registry.NodesOf("fake", NodeKind.Trigger));
    }

    [Fact]
    public void Rejects_two_nodes_with_the_same_type()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            new NodeRegistry([Fake], [new EchoReaction(), new EchoReaction()]));

        Assert.Contains("registered 2 times", e.Message);
    }

    [Fact]
    public void Rejects_a_node_of_an_unknown_service()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            new NodeRegistry([Fake], [new EchoReaction("other.echo")]));

        Assert.Contains("unknown service 'other'", e.Message);
    }

    [Theory]
    [InlineData("noservice")]
    [InlineData("Fake.Echo")]
    [InlineData("fake.echo.more")]
    public void Rejects_a_badly_formed_type(string type)
    {
        Assert.Throws<InvalidOperationException>(() => new NodeRegistry([Fake], [new EchoReaction(type)]));
    }
}
