using EnglishCoach.Options;

var builder = WebApplication.CreateBuilder(args);

// ---- Logging -------------------------------------------------------------
// Console logging is on by default; we set levels in appsettings.json.
// Later steps log each conversation turn so you can review your practice.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.TimestampFormat = "HH:mm:ss ";
});

// ---- Configuration -------------------------------------------------------
// Options pattern: bind + validate settings, and FAIL FAST at startup
// if something (e.g. the API key) is missing - better than failing mid-chat.
builder.Services
    .AddOptions<AnthropicOptions>()
    .Bind(builder.Configuration.GetSection(AnthropicOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

var app = builder.Build();

var logger = app.Services.GetRequiredService<ILogger<Program>>();

// ---- Endpoints -----------------------------------------------------------
// Simple health check: proves the server is up (also useful after deploying).
app.MapGet("/health", () =>
{
    logger.LogInformation("Health check requested");
    return Results.Ok(new { status = "ok", time = DateTime.UtcNow });
});

logger.LogInformation("EnglishCoach starting. Environment: {Env}", app.Environment.EnvironmentName);
app.Run();
