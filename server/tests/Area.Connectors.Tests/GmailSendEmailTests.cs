using System.Net;
using System.Text;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Gmail;

namespace Area.Connectors.Tests;

public class GmailSendEmailTests
{
    private static readonly GmailOptions WithToken = new("env-token", "me");

    private static FakeGmail Accepting() =>
        new(_ => FakeGmail.Json("""{ "id": "sent-1", "threadId": "thread-1", "labelIds": ["SENT"], "size": 321 }"""));

    private static Task<System.Text.Json.Nodes.JsonObject> Send(FakeGmail gmail, string parameters, GmailOptions? options = null) =>
        new SendEmailReaction(gmail, options ?? WithToken).ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "run-1/step-1", JsonDocument.Parse(parameters).RootElement, new NotConnected()),
            CancellationToken.None);

    private static string DecodeRaw(string body)
    {
        var raw = JsonDocument.Parse(body).RootElement.GetProperty("raw").GetString()!;
        Assert.DoesNotContain('+', raw);
        Assert.DoesNotContain('/', raw);
        Assert.DoesNotContain('=', raw);

        var base64 = raw.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }

    [Fact]
    public async Task The_raw_message_is_base64url_and_carries_the_headers_and_body()
    {
        var gmail = Accepting();

        // "?>>" and "ü" push the base64 alphabet into + and /, which base64url must replace.
        var output = await Send(gmail, """
            { "to": "bob@example.com", "cc": "carol@example.com", "subject": "Build ü?>>", "body": "It passed ü?>>" }
            """);

        Assert.Equal("sent-1", (string?)output["message_id"]);
        Assert.Equal("thread-1", (string?)output["thread_id"]);

        var request = Assert.Single(gmail.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer env-token", request.Authorization);

        var message = DecodeRaw(request.Body!);
        Assert.Contains("To: bob@example.com\r\n", message);
        Assert.Contains("Cc: carol@example.com\r\n", message);
        Assert.Contains("Subject: Build ü?>>\r\n", message);
        Assert.Contains("Content-Type: text/plain; charset=UTF-8\r\n", message);
        Assert.EndsWith("\r\n\r\nIt passed ü?>>", message);
    }

    [Fact]
    public async Task Html_switches_the_content_type_and_cc_is_left_out_when_absent()
    {
        var gmail = Accepting();

        await Send(gmail, """{ "to": "bob@example.com", "subject": "Hi", "body": "<b>Hi</b>", "html": true }""");

        var message = DecodeRaw(Assert.Single(gmail.Requests).Body!);
        Assert.Contains("Content-Type: text/html; charset=UTF-8\r\n", message);
        Assert.DoesNotContain("Cc:", message);
    }

    [Fact]
    public async Task A_line_break_in_the_subject_cannot_add_a_header()
    {
        var gmail = Accepting();

        await Send(gmail, """{ "to": "bob@example.com", "subject": "Hi\r\nBcc: eve@example.com", "body": "x" }""");

        var message = DecodeRaw(Assert.Single(gmail.Requests).Body!);
        Assert.DoesNotContain("\r\nBcc:", message);
    }

    [Fact]
    public async Task A_400_is_permanent_with_the_rejected_code()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json(
            """{ "error": { "code": 400, "message": "Invalid To header" } }""", HttpStatusCode.BadRequest));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Send(gmail, """{ "to": "bob@example.com", "subject": "Hi", "body": "x" }"""));

        Assert.Equal("gmail_rejected", error.Code);
    }

    [Theory]
    [InlineData("""{ "subject": "Hi", "body": "x" }""")]
    [InlineData("""{ "to": "not an address", "subject": "Hi", "body": "x" }""")]
    [InlineData("""{ "to": "bob@example.com", "cc": "nope", "subject": "Hi", "body": "x" }""")]
    [InlineData("""{ "to": "bob@example.com", "subject": "", "body": "x" }""")]
    [InlineData("""{ "to": "bob@example.com", "subject": "Hi", "body": "" }""")]
    public async Task Bad_parameters_fail_with_invalid_params_before_any_call(string parameters)
    {
        var gmail = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Send(gmail, parameters));

        Assert.Equal("invalid_params", error.Code);
        Assert.Empty(gmail.Requests);
    }

    [Fact]
    public async Task Without_any_token_the_send_fails_permanently()
    {
        var gmail = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Send(gmail, """{ "to": "bob@example.com", "subject": "Hi", "body": "x" }""", new GmailOptions(null, "me")));

        Assert.Equal("no_credentials", error.Code);
        Assert.Empty(gmail.Requests);
    }
}
