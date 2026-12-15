using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Api.Endpoints;

namespace Area.Api.Tests;

// The examples in /openapi.json are only worth publishing if the server agrees with them: request
// examples are posted to a real server, answer examples are read back through the real response types.
// Needs Docker (the routes need an account, so a real database).
[Trait("Category", "Integration")]
public sealed class OpenApiExamplesTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // Every example of the served document, by operation id and media type, in the order they are declared.
    [Fact]
    public async Task Each_documented_operation_carries_its_examples()
    {
        var document = JsonNode.Parse(await api.Client().GetStringAsync("/openapi.json"))!;
        var examples = new Dictionary<string, int>();
        foreach (var path in document["paths"]!.AsObject())
        {
            foreach (var operation in path.Value!.AsObject())
            {
                var id = (string)operation.Value!["operationId"]!;
                Count(examples, id + " request", operation.Value["requestBody"]?["content"]?["application/json"]);
                foreach (var response in operation.Value["responses"]!.AsObject())
                {
                    foreach (var media in response.Value!["content"]?.AsObject() ?? [])
                    {
                        Count(examples, $"{id} {response.Key}", media.Value);
                    }
                }
            }
        }

        Assert.Equal(1, examples["Register request"]);
        Assert.Equal(1, examples["Login request"]);
        Assert.Equal(1, examples["Login 200"]);
        Assert.Equal(2, examples["CreateArea request"]);
        Assert.Equal(1, examples["CreateArea 400"]);
        Assert.Equal(1, examples["UpdateArea request"]);
        Assert.Equal(1, examples["ListAreas 200"]);
        Assert.Equal(1, examples["ListAreaRuns 200"]);
        Assert.Equal(1, examples["ListAreaDeadLetters 200"]);
    }

    private static void Count(Dictionary<string, int> into, string key, JsonNode? media) =>
        into[key] = media?["examples"]?.AsObject().Count ?? 0;

    // The answers are read with the response types of the API and written back: nothing may be lost or renamed.
    [Theory]
    [InlineData(OpenApiExamples.UserAnswer, typeof(UserResponse))]
    [InlineData(OpenApiExamples.LoginAnswer, typeof(TokenResponse))]
    [InlineData(OpenApiExamples.AreaAnswer, typeof(AreaResponse))]
    [InlineData(OpenApiExamples.DisabledAreaAnswer, typeof(AreaResponse))]
    [InlineData(OpenApiExamples.AreaListAnswer, typeof(AreaSummary[]))]
    [InlineData(OpenApiExamples.RunListAnswer, typeof(RunResponse[]))]
    [InlineData(OpenApiExamples.DeadLetterListAnswer, typeof(RunResponse[]))]
    public void An_answer_example_is_what_the_response_type_writes(string example, Type type)
    {
        var written = JsonSerializer.Serialize(JsonSerializer.Deserialize(example, type, Web), type, Web);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(example), JsonNode.Parse(written)),
            $"The example does not round-trip through {type.Name}.\nExample: {example}\nWritten: {written}");
    }

    [Fact]
    public async Task The_request_examples_are_accepted_by_the_server()
    {
        var client = api.Client();

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, "/auth/register", OpenApiExamples.RegisterBody)).StatusCode);
        var login = await PostAsync(client, "/auth/login", OpenApiExamples.LoginBody);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var created = await PostAsync(client, "/areas", OpenApiExamples.CreateAreaBody);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var withCondition = await PostAsync(client, "/areas", OpenApiExamples.CreateAreaWithConditionBody);
        Assert.Equal(HttpStatusCode.Created, withCondition.StatusCode);

        var area = (await created.Content.ReadFromJsonAsync<AreaResponse>())!;
        var patch = await client.PatchAsync($"/areas/{area.Id}", Json(OpenApiExamples.UpdateAreaBody));
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.False((await patch.Content.ReadFromJsonAsync<AreaResponse>())!.Enabled);
    }

    // Each 400 example is what the server answers to a request that breaks exactly those rules.
    [Fact]
    public async Task The_400_examples_are_what_the_server_answers()
    {
        var register = await PostAsync(api.Client(), "/auth/register", """{ "email": "nope", "password": "short" }""");
        await AssertSame(OpenApiExamples.Problem(OpenApiExamples.RegisterErrors), register);

        // Its own account: the example email is taken by the test above.
        var client = await api.LoggedInClientAsync();

        var create = await PostAsync(client, "/areas", """
            { "name": "  ",
              "definition": { "schemaVersion": 1,
                              "trigger": { "id": "trigger", "type": "gmail.archive", "params": {} },
                              "steps": [ { "id": "notify", "type": "ntfy.send_notification",
                                           "params": { "topic": "area-demo", "message": "x" } } ] } }
            """);
        await AssertSame(OpenApiExamples.Problem(OpenApiExamples.CreateAreaErrors), create);

        var area = (await (await PostAsync(client, "/areas", OpenApiExamples.CreateAreaBody)).Content.ReadFromJsonAsync<AreaResponse>())!;
        var runs = await client.GetAsync($"/areas/{area.Id}/runs?limit=abc");
        await AssertSame(OpenApiExamples.Problem(OpenApiExamples.ListRunsErrors), runs);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string json) =>
        client.PostAsync(path, Json(json));

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task AssertSame(JsonObject expected, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.True(JsonNode.DeepEquals(expected, actual),
            $"The 400 example differs from the server's answer.\nExample: {expected.ToJsonString()}\nServer:  {actual.ToJsonString()}");
    }
}
