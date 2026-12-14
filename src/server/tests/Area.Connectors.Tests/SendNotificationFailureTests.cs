using Area.Abstractions;
using static Area.Connectors.Tests.NtfyTestKit;

namespace Area.Connectors.Tests;

public class SendNotificationFailureTests
{
    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public async Task Dot_topics_are_rejected_before_any_request(string topic)
    {
        var handler = new FakeHandler(Ok);

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(Reaction(handler), Parameters(topic, "hi")));

        Assert.Equal("invalid_topic", error.Code);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(413)]
    public async Task A_client_error_is_permanent(int status)
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Run(Reaction(new FakeHandler(Status(status))), Parameters("alerts", "hi")));

        Assert.Equal("notification_rejected", error.Code);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(408)]
    [InlineData(429)]
    public async Task A_server_error_a_request_timeout_or_a_rate_limit_is_transient(int status)
    {
        await Assert.ThrowsAsync<TransientNodeException>(
            () => Run(Reaction(new FakeHandler(Status(status))), Parameters("alerts", "hi")));
    }

    [Fact]
    public async Task The_retry_after_of_a_rate_limit_is_given_to_the_engine()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(30));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Run(Reaction(handler), Parameters("alerts", "hi")));

        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
    }

    [Fact]
    public async Task A_transport_failure_and_a_timeout_are_transient()
    {
        var down = new FakeHandler(_ => throw new HttpRequestException("connection refused"));
        var slow = new FakeHandler(_ => throw new TaskCanceledException("timeout"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(Reaction(down), Parameters("alerts", "hi")));
        await Assert.ThrowsAsync<TransientNodeException>(() => Run(Reaction(slow), Parameters("alerts", "hi")));
    }

    [Fact]
    public async Task A_cancellation_by_the_caller_is_not_turned_into_a_retry()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var reaction = Reaction(new FakeHandler(Ok));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Run(reaction, Parameters("alerts", "hi"), ct: cts.Token));
    }

    [Fact]
    public async Task An_error_message_repeats_neither_the_topic_nor_the_answer_body()
    {
        const string topic = "secret-topic-xyz";
        var body = $$"""{"error":"topic {{topic}} is protected, token tk_abc123"}""";

        foreach (var status in new[] { 403, 500 })
        {
            var reaction = Reaction(new FakeHandler(Status(status, body)));
            var error = await Assert.ThrowsAnyAsync<Exception>(() => Run(reaction, Parameters(topic, "hi")));

            Assert.DoesNotContain(topic, error.Message);
            Assert.DoesNotContain("tk_abc123", error.Message);
        }
    }

    [Fact]
    public async Task An_answer_without_an_id_still_counts_as_sent()
    {
        var output = await Run(Reaction(new FakeHandler(Status(200, "not json"))), Parameters("alerts", "hi"));

        Assert.Equal("", output["message_id"]!.GetValue<string>());
    }
}
