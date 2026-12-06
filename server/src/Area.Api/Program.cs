using Area.Api.Endpoints;
using Area.Connectors.Timer;
using Area.Core;
using Area.Core.Catalog;
using Area.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddAreaCore();
builder.Services.AddAreaData(builder.Configuration);

// Connectors: one line per service.
builder.Services.AddTimerConnector();

var app = builder.Build();

// Fail fast: building the catalogue checks the registry and every schema at boot.
app.Services.GetRequiredService<AboutCatalog>();

// The database is part of the stack, so its schema comes from the migrations in Git
// before the first request is served. Retries while PostgreSQL finishes starting.
await app.Services.ApplyAreaMigrationsAsync(app.Logger);

app.MapOpenApi("/openapi.json");
app.MapAboutEndpoints();

app.Run();

// Lets the tests start the app with WebApplicationFactory<Program>.
public partial class Program;
