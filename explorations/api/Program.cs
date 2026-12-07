using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Database")
    ?? "Host=localhost;Port=5432;Database=area;Username=area;Password=area";

builder.Services.AddDbContext<AppDb>(o => o.UseNpgsql(connectionString));
builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// Demo choice: no migrations, the table is created at startup (EnsureCreated).
// Retry because the DB may still be starting.
for (var attempt = 1; ; attempt++)
{
    try
    {
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDb>().Database.EnsureCreated();
        break;
    }
    catch (Exception e) when (attempt < 15)
    {
        app.Logger.LogWarning("DB not ready ({Message}), retry {Attempt}/15", e.Message, attempt);
        Thread.Sleep(2000);
    }
}

app.UseCors();
app.MapOpenApi(); // GET /openapi/v1.json

app.MapGet("/health", async (AppDb db) =>
    await db.Database.CanConnectAsync()
        ? Results.Ok(new { status = "ok", db = "up" })
        : Results.Json(new { status = "error", db = "down" }, statusCode: 503))
    .WithName("Health").WithTags("Infra");

var clicks = app.MapGroup("/api/clicks").WithTags("Clicks");
clicks.MapGet("/", async (AppDb db) => new CountResponse(await db.Clicks.CountAsync()))
    .WithName("GetClicks").WithDescription("Number of clicks stored in the database")
    .Produces<CountResponse>();
clicks.MapPost("/", async (AppDb db) =>
    {
        db.Clicks.Add(new Click());
        await db.SaveChangesAsync();
        return Results.Ok(new CountResponse(await db.Clicks.CountAsync()));
    })
    .WithName("AddClick").WithDescription("Inserts a click and returns the new count")
    .Produces<CountResponse>();

app.MapGet("/about.json", (HttpContext ctx) => new
{
    client = new { host = ctx.Connection.RemoteIpAddress is { IsIPv4MappedToIPv6: true } ip ? ip.MapToIPv4().ToString() : ctx.Connection.RemoteIpAddress?.ToString() },
    server = new { current_time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), services = Array.Empty<object>() }
}).WithName("About").WithTags("Infra");

app.Run();

record CountResponse(int Count);

class Click
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Click> Clicks => Set<Click>();
}
