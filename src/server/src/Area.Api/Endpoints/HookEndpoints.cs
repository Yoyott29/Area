using System.Text;
using System.Text.Json;
using Area.Abstractions;
using Area.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Endpoints;

public sealed record HookReceivedResponse(bool Received);

public sealed record HookTestResponse(bool Ok, string Method);

// Incoming webhooks: anonymous, the area id in the URL is the secret.
public static class HookEndpoints
{
    private const int MaxBodyBytes = 256 * 1024;

    public static IEndpointRouteBuilder MapHookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/hooks/{areaId:guid}", Receive)
            .WithName("ReceiveHook")
            .WithTags("Hooks")
            .WithSummary("Feeds the webhook trigger of an automation; any JSON, form or text body.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
        app.MapGet("/hooks/{areaId:guid}", () => TypedResults.Ok(new HookTestResponse(true, "POST")))
            .WithName("TestHook")
            .WithTags("Hooks")
            .WithSummary("Lets a browser check a webhook URL.");
        return app;
    }

    private static async Task<Results<Accepted<HookReceivedResponse>, NotFound, StatusCodeHttpResult>> Receive(
        Guid areaId,
        HttpRequest request,
        [FromServices] AreaDb db,
        [FromServices] IWebhookInbox inbox,
        [FromServices] TimeProvider clock,
        CancellationToken ct)
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == areaId, ct);
        if (area is null)
        {
            return TypedResults.NotFound();
        }

        // Read at most the limit + 1 byte, so a chunked body cannot go past it either.
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBodyBytes)
            {
                return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }
        }
        var text = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        inbox.Push(areaId, ToPayload(request.ContentType, text));

        // The scheduler polls a due area, so make this one due now.
        if (area.Enabled && area.TriggerType.StartsWith("webhook.", StringComparison.Ordinal))
        {
            area.NextPollAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        return TypedResults.Accepted((string?)null, new HookReceivedResponse(true));
    }

    // JSON as is, form fields as an object, anything else as { text }.
    private static JsonElement ToPayload(string? contentType, string text)
    {
        var type = contentType?.ToLowerInvariant() ?? "";
        if (type.Contains("json") || (type.Length == 0 && text.TrimStart().StartsWith('{')))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                // Not valid JSON after all: keep it as text.
            }
        }
        if (type.Contains("x-www-form-urlencoded"))
        {
            var fields = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(text)
                .ToDictionary(p => p.Key, p => p.Value.ToString());
            return JsonSerializer.SerializeToElement(fields);
        }
        return JsonSerializer.SerializeToElement(new { text });
    }
}
