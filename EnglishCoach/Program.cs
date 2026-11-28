using EnglishCoach.Models;
using EnglishCoach.Options;
using EnglishCoach.Services;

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

// ---- Services ------------------------------------------------------------
// Typed HttpClient: the factory manages connections for us.
builder.Services.AddHttpClient<ClaudeChatService>(c =>
    c.BaseAddress = new Uri("https://api.anthropic.com/"));

var app = builder.Build();

var logger = app.Services.GetRequiredService<ILogger<Program>>();

// ---- Endpoints -----------------------------------------------------------
// Serve the web page from wwwroot/ (index.html is the default document).
app.UseDefaultFiles();
app.UseStaticFiles();

// Simple health check: proves the server is up (also useful after deploying).
app.MapGet("/health", () =>
{
    logger.LogInformation("Health check requested");
    return Results.Ok(new { status = "ok", time = DateTime.UtcNow });
});

// POST /chat  { "messages": [ { "role": "user", "content": "Hello" } ] }
app.MapPost("/chat", async (ChatRequest req, ClaudeChatService chat, CancellationToken ct) =>
{
    // Basic validation: need at least one message, and the last must be from the user.
    if (req.Messages is not { Count: > 0 } || req.Messages[^1].Role != "user")
    {
        logger.LogWarning("Rejected /chat request: invalid messages");
        return Results.BadRequest(new { error = "Send at least one message; the last must have role 'user'." });
    }

    try
    {
        var reply = await chat.GetReplyAsync(req.Messages, ct);
        return Results.Ok(new ChatResponse(reply));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Chat failed");
        return Results.Problem("The coach is unavailable right now. Please try again.");
    }
});

logger.LogInformation("EnglishCoach starting. Environment: {Env}", app.Environment.EnvironmentName);
app.Run();
