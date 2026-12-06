using Area.Api.Endpoints;
using Area.Api.Health;
using Area.Connectors.Timer;
using Area.Core;
using Area.Core.Catalog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options => options.AddHealthDocument());
builder.Services.AddAreaHealth();
builder.Services.AddAreaCore();

// Connectors: one line per service.
builder.Services.AddTimerConnector();

var app = builder.Build();

// Fail fast: building the catalogue checks the registry and every schema at boot.
app.Services.GetRequiredService<AboutCatalog>();

app.MapOpenApi("/openapi.json");
app.MapAboutEndpoints();
app.MapAreaHealth();

app.Run();

// Lets the tests start the app with WebApplicationFactory<Program>.
public partial class Program;
