var builder = WebApplication.CreateSlimBuilder(args);
builder.Logging.ClearProviders();
var app = builder.Build();
app.MapGet("/json", () => Results.Json(new { message = "Hello, World!" }));
app.Run("http://127.0.0.1:5101");
