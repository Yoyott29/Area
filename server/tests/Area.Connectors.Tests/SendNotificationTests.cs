using System.Text;
using static Area.Connectors.Tests.NtfyTestKit;

namespace Area.Connectors.Tests;

public class SendNotificationTests
{
    [Theory]
    [InlineData("""{ "message": "hi" }""", "topic")]
    [InlineData("""{ "topic": "t" }""", "message")]
    [InlineData("""{ "topic": "", "message": "hi" }""", "topic")]
    public void Topic_and_message_are_required(string parameters, string missing)
    {
        var reaction = Reaction(new FakeHandler(Ok));

        Assert.Contains(reaction.Validate(Json(parameters)), e => e.Path == missing);
    }

    [Fact]
    public async Task The_title_is_optional_and_no_header_is_sent_without_it()
    {
        var handler = new FakeHandler(Ok);
        var reaction = Reaction(handler);

        Assert.Empty(reaction.Validate(Json("""{ "topic": "t", "message": "hi" }""")));
        var output = await Run(reaction, """{ "topic": "t", "message": "hi" }""");

        Assert.False(Assert.Single(handler.Requests).Headers.Contains("Title"));
        Assert.Equal("abc123", output["message_id"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_literal_message_reaches_the_body_unchanged()
    {
        var handler = new FakeHandler(Ok);

        await Run(Reaction(handler), Parameters("alerts", "Urgent: caf\u00e9 down, 100% {not a template}"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("Urgent: caf\u00e9 down, 100% {not a template}", handler.LastBody);
        Assert.Equal("text/plain", request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("utf-8", request.Content.Headers.ContentType.CharSet);
    }

    [Fact]
    public async Task The_title_travels_as_an_encoded_word_that_decodes_to_the_title()
    {
        var handler = new FakeHandler(Ok);
        const string title = "Urgent \u2615 caf\u00e9\r\nInjected: header";

        await Run(Reaction(handler), Parameters("alerts", "body", title));

        var header = Assert.Single(Assert.Single(handler.Requests).Headers.GetValues("Title"));
        Assert.StartsWith("=?UTF-8?B?", header);
        Assert.EndsWith("?=", header);
        var base64 = header["=?UTF-8?B?".Length..^2];
        Assert.Equal(title, Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
    }

    [Theory]
    [InlineData("a b/c", "/a%20b%2Fc")]
    [InlineData("caf\u00e9", "/caf%C3%A9")]
    [InlineData("https://evil.example/x", "/https%3A%2F%2Fevil.example%2Fx")]
    public async Task The_topic_is_escaped_and_cannot_leave_the_server(string topic, string path)
    {
        var handler = new FakeHandler(Ok);

        await Run(Reaction(handler), Parameters(topic, "hi"));

        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Equal("ntfy.test", uri.Host);
        Assert.Equal(path, uri.AbsolutePath);
    }

    [Fact]
    public async Task A_server_path_is_kept_in_front_of_the_topic()
    {
        var handler = new FakeHandler(Ok);

        await Run(Reaction(handler, "https://example.test/ntfy/"), Parameters("alerts", "hi"));

        Assert.Equal("/ntfy/alerts", Assert.Single(handler.Requests).RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task The_idempotency_key_becomes_the_sequence_id_that_ntfy_accepts()
    {
        var handler = new FakeHandler(Ok);
        var reaction = Reaction(handler);
        const string run = "6f1c2d3e-0000-4000-8000-000000000001";

        await Run(reaction, Parameters("alerts", "hi"), $"{run}:node-1");
        await Run(reaction, Parameters("alerts", "hi"), $"{run}:node-1");
        await Run(reaction, Parameters("alerts", "hi"), $"{run}:node-2");

        var ids = handler.Requests.Select(r => Assert.Single(r.Headers.GetValues("X-Sequence-ID"))).ToList();
        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[2]);
        Assert.Matches("^[A-Za-z0-9_-]{1,64}$", ids[0]);
        Assert.False(handler.Requests[0].Headers.Contains("X-Dedup-Id"));
    }

    [Fact]
    public async Task A_message_over_the_limit_is_cut_below_the_attachment_threshold()
    {
        var handler = new FakeHandler(Ok);
        // 3 bytes per character, so the byte limit falls inside a character and must step back.
        var message = new string('\u20ac', 2000);

        await Run(Reaction(handler), Parameters("alerts", message));

        Assert.Equal(4095, Encoding.UTF8.GetByteCount(handler.LastBody!));
        Assert.Equal(1365, handler.LastBody!.Length);
        Assert.DoesNotContain('\uFFFD', handler.LastBody);
    }

    [Fact]
    public async Task A_message_at_the_limit_is_sent_whole()
    {
        var handler = new FakeHandler(Ok);
        var message = new string('m', Area.Connectors.Ntfy.SendNotificationReaction.MaxMessageBytes);

        await Run(Reaction(handler), Parameters("alerts", message));

        Assert.Equal(message, handler.LastBody);
    }
}
