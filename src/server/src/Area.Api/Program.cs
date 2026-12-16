using Area.Abstractions;
using Area.Api;
using Area.Api.Auth;
using Area.Api.Endpoints;
using Area.Api.Health;
using Area.Connectors.Discord;
using Area.Connectors.GitHub;
using Area.Connectors.Ntfy;
using Area.Connectors.Gmail;
using Area.Connectors.Timer;
using Area.Connectors.Feeds;
using Area.Connectors.Data;
using Area.Connectors.Messaging;
using Area.Connectors.Productivity;
using Area.Connectors.Logic;
using Area.Connectors.Utilities;
using Area.Core;
using Area.Core.Catalog;
using Area.Engine;
using Area.Infrastructure;
using Area.Infrastructure.OAuth;

using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options => options.AddHealthDocument().AddBearerDocument().AddValidationCodesDocument().AddExamplesDocument());
// A body the binder cannot parse throws, so UseValidationProblems can answer it with the usual 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddAreaHealth();
builder.Services.AddAreaCors(builder.Configuration);
builder.Services.AddAreaAuth(builder.Configuration);
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.TryAddSingleton<IWebhookInbox, InMemoryWebhookInbox>();
builder.Services.AddAreaCore();
builder.Services.AddAreaData(builder.Configuration);
builder.Services.AddAreaOAuth(builder.Configuration);
builder.Services.AddAreaEngine(builder.Configuration);

// Connectors: one line per service.
builder.Services.AddTimerConnector();
builder.Services.AddGitHubConnector(builder.Configuration);
builder.Services.AddDiscordConnector();
builder.Services.AddNtfyConnector(builder.Configuration["NTFY_SERVER"]);
builder.Services.AddGmailConnector(builder.Configuration);
builder.Services.AddLogicConnectors(builder.Configuration);
builder.Services.AddFeedsConnectors(builder.Configuration);
builder.Services.AddDataConnectors(builder.Configuration);
builder.Services.AddMessagingConnectors(builder.Configuration);
builder.Services.AddProductivityConnectors(builder.Configuration);
builder.Services.AddUtilitiesConnectors(builder.Configuration);

var app = builder.Build();

// What the configuration leaves weak, said before the first request rather than as a symptom later.
foreach (var warning in StartupWarnings.Describe(app.Configuration))
{
    app.Logger.LogWarning(warning);
}

// Fail fast: building the catalogue checks the registry and every schema at boot.
app.Services.GetRequiredService<AboutCatalog>();

// The database is part of the stack, so its schema comes from the migrations in Git
// before the first request is served. Retries while PostgreSQL finishes starting.
await app.Services.ApplyAreaMigrationsAsync(app.Logger);

app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi.json", "AREA API v1");
    options.DocumentTitle = "AREA API";
});

app.UseCors();
app.UseValidationProblems();
// Read the token first (who?), then apply the route's rules (allowed?).
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi("/openapi.json");
app.MapAboutEndpoints();
app.MapAuthEndpoints();
app.MapOidcEndpoints();
app.MapAreaEndpoints();
app.MapConnectionEndpoints();
app.MapDashboardEndpoints();
app.MapHookEndpoints();
app.MapAreaHealth();

app.Run();

// Lets the tests start the app with WebApplicationFactory<Program>.
public partial class Program;
