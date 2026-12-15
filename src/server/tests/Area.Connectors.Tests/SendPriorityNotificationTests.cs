using Area.Abstractions;
using static Area.Connectors.Tests.NtfyTestKit;

namespace Area.Connectors.Tests;

public class SendPriorityNotificationTests
{
    [Theory]
    [InlineData("""{ "message": "hi", "priority": 3 }""", "topic")]
    [InlineData("""{ "topic": "t", "priority": 3 }""", "message")]
    [InlineData("""{ "topic": "t", "message": "hi" }""", "priority")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 0 }""", "priority")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 6 }""", "priority")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 3, "click": "ftp://example.org" }""", "click")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 3, "click": "https://example.org/a b" }""", "click")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 3, "click": "https://example.org/\r\nX-Evil: 1" }""", "click")]
    [InlineData("""{ "topic": "t", "message": "hi", "priority": 3, "click": "https://example.org/café" }""", "click")]
    public void Topic_message_and_a_priority_from_1_to_5_are_required_and_click_must_be_a_web_address(string parameters, string path)
    {
        var reaction = PriorityReaction(new FakeHandler(Ok));

        Assert.Contains(reaction.Validate(Json(parameters)), e => e.Path == path);
    }

    [Fact]
    public async Task Priority_and_click_travel_as_ntfy_headers_beside_the_message()
    {
        var handler = new FakeHandler(Ok);

        var output = await Run(PriorityReaction(handler),
            """{ "topic": "alerts", "title": "Prod", "message": "Disk full", "priority": 5, "click": "https://example.org/dash?id=1" }""");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/alerts", request.RequestUri!.AbsolutePath);
        Assert.Equal("5", Assert.Single(request.Headers.GetValues("Priority")));
        Assert.Equal("https://example.org/dash?id=1", Assert.Single(request.Headers.GetValues("Click")));
        Assert.StartsWith("=?UTF-8?B?", Assert.Single(request.Headers.GetValues("Title")));
        Assert.Equal("Disk full", handler.LastBody);
        Assert.Equal("abc123", output["message_id"]!.GetValue<string>());
        Assert.Equal(5, output["priority"]!.GetValue<int>());
    }

    [Fact]
    public async Task Without_a_click_address_no_click_header_is_sent()
    {
        var handler = new FakeHandler(Ok);

        await Run(PriorityReaction(handler), """{ "topic": "alerts", "message": "hi", "priority": 1 }""");

        var request = Assert.Single(handler.Requests);
        Assert.False(request.Headers.Contains("Click"));
        Assert.Equal("1", Assert.Single(request.Headers.GetValues("Priority")));
    }

    [Fact]
    public async Task A_retry_of_the_same_step_reuses_the_sequence_id_of_the_first_attempt()
    {
        var handler = new FakeHandler(Ok);
        var reaction = PriorityReaction(handler);
        const string parameters = """{ "topic": "alerts", "message": "hi", "priority": 4 }""";

        await Run(reaction, parameters, key: "run1:alert");
        await Run(reaction, parameters, key: "run1:alert");
        await Run(reaction, parameters, key: "run2:alert");

        var ids = handler.Requests.Select(r => Assert.Single(r.Headers.GetValues("X-Sequence-ID"))).ToList();
        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[2]);
    }

    [Theory]
    [InlineData(400, typeof(PermanentNodeException))]
    [InlineData(429, typeof(TransientNodeException))]
    [InlineData(503, typeof(TransientNodeException))]
    public async Task Failures_are_classified_like_the_plain_notification(int status, Type expected)
    {
        var reaction = PriorityReaction(new FakeHandler(Status(status)));

        await Assert.ThrowsAsync(expected, () => Run(reaction, """{ "topic": "alerts", "message": "hi", "priority": 3 }"""));
    }
}
