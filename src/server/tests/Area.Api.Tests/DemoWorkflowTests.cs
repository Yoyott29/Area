using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Api.Endpoints;

namespace Area.Api.Tests;

/// <summary>
/// The workflow of the final demo, src/server/examples/demo-bug-triage.json, is saved through the API like
/// a client would: the shipped file must stay valid against the real catalogue. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DemoWorkflowTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    [Fact]
    public async Task The_demo_workflow_is_accepted_and_has_four_reactions_on_its_bug_branch()
    {
        var definition = JsonDocument.Parse(await File.ReadAllTextAsync(DemoPath())).RootElement;
        var client = await api.LoggedInClientAsync();

        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Bug triage", definition));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(4, definition.GetProperty("then").GetArrayLength());
        Assert.Equal(1, definition.GetProperty("else").GetArrayLength());
    }

    private static string DemoPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Area.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("Area.sln not found above the test binaries"),
            "examples", "demo-bug-triage.json");
    }
}
