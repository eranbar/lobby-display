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

// Azure Speech settings are optional (no ValidateOnStart).
builder.Services.Configure<AzureSpeechOptions>(builder.Configuration.GetSection(AzureSpeechOptions.SectionName));

// ---- Services ------------------------------------------------------------
builder.Services.AddHttpClient<AzureSpeechTokenService>();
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

// GET /speech-token -> { configured, token, region }. configured=false means "use browser speech".
app.MapGet("/speech-token", async (AzureSpeechTokenService azure, CancellationToken ct) =>
{
    if (!azure.IsConfigured)
    {
        logger.LogInformation("Azure Speech not configured - client will use browser speech");
        return Results.Ok(new { configured = false });
    }
    try
    {
        var token = await azure.GetTokenAsync(ct);
        return Results.Ok(new { configured = true, token, region = azure.Region });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Could not get Azure token");
        return Results.Ok(new { configured = false }); // degrade gracefully
    }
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

// POST /feedback  { "text": "I am agree with you", "context": "optional previous line" }
// Returns grammar/vocabulary feedback, or 204 if none could be produced.
app.MapPost("/feedback", async (FeedbackRequest req, ClaudeChatService chat, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Text))
        return Results.BadRequest(new { error = "Text is required." });
    try
    {
        var fb = await chat.GetFeedbackAsync(req.Text, req.Context, ct);
        return fb is null ? Results.NoContent() : Results.Ok(fb);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Feedback failed");
        return Results.NoContent(); // feedback is optional - never break the conversation
    }
});

logger.LogInformation("EnglishCoach starting. Environment: {Env}", app.Environment.EnvironmentName);
app.Run();
