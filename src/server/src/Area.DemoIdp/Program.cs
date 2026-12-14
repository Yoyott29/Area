using Area.DemoIdp;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);

// The request line of /authorize carries the state, and the health check fires every few seconds: only
// warnings and errors of the framework reach the log, never a per-request line.
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

// Resolved on first use, so the final configuration (environment variables, or a test host's settings) is what counts.
builder.Services.AddSingleton(sp => DemoIdpOptions.From(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IdpStore>();

var app = builder.Build();

// Codes and tokens travel in redirects and bodies: never cached, never leaked through a Referer.
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next();
});

IdpEndpoints.Map(app);

app.Run();

// Lets a test host (WebApplicationFactory<Program>) start this app in process.
public partial class Program { }
