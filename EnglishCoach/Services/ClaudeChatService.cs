using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EnglishCoach.Models;
using EnglishCoach.Options;
using Microsoft.Extensions.Options;

namespace EnglishCoach.Services;

/// <summary>
/// Talks to the Anthropic Messages API over plain HTTP.
/// (Plain HttpClient keeps the example dependency-free and shows what is really sent.)
/// </summary>
public sealed class ClaudeChatService
{
    // The "personality" of the coach. Short sentences because replies are read aloud.
    private const string SystemPrompt = """
        You are a friendly business-English conversation partner helping the user
        prepare for a business trip abroad.
        Rules:
        - Play a realistic business counterpart (colleague, client, hotel staff).
        - Keep every reply SHORT: 1-3 sentences. It will be read aloud.
        - Always end with a question so the conversation keeps going.
        - Use natural, professional English at an upper-intermediate level.
        - Do not use lists, markdown or emojis (they sound bad when spoken).
        """;

    private readonly HttpClient _http;
    private readonly AnthropicOptions _options;
    private readonly ILogger<ClaudeChatService> _logger;

    public ClaudeChatService(HttpClient http, IOptions<AnthropicOptions> options, ILogger<ClaudeChatService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    // Instructions for the "language teacher" call. It must answer with JSON only.
    private const string FeedbackPrompt = """
        You are an English teacher. The user is a non-native speaker practising spoken
        business English. You get ONE sentence they said (transcribed from speech, so ignore
        punctuation and capitalisation). Reply with ONLY a JSON object, no other text:
        {"isCorrect": boolean, "corrected": string, "issues": [string], "better": string}
        - isCorrect: true if grammar and word choice are fine.
        - corrected: the sentence with grammar/word errors fixed (same as input if correct).
        - issues: at most 3 short, simple explanations of what was wrong (empty if correct).
        - better: a more natural or more professional way to say it in a business setting.
        """;

    /// <summary>Sends the conversation to Claude and returns the reply text.</summary>
    public async Task<string> GetReplyAsync(IReadOnlyList<ChatMessage> history, CancellationToken ct)
    {
        _logger.LogInformation("Chat: sending {Count} message(s) to model {Model}", history.Count, _options.Model);
        var reply = await SendAsync(SystemPrompt, history, maxTokens: 300, ct);
        _logger.LogInformation("Chat: reply received ({Chars} chars)", reply.Length);
        return reply;
    }

    /// <summary>
    /// Asks Claude to review one sentence. Returns null if the model's answer
    /// can't be parsed (feedback is a bonus, so we never crash the conversation over it).
    /// </summary>
    public async Task<FeedbackResponse?> GetFeedbackAsync(string text, string? context, CancellationToken ct)
    {
        _logger.LogInformation("Feedback: reviewing sentence ({Chars} chars)", text.Length);

        var prompt = string.IsNullOrWhiteSpace(context)
            ? $"Sentence: {text}"
            : $"Previous line from the other person: {context}\nSentence: {text}";
        var raw = await SendAsync(FeedbackPrompt, new[] { new ChatMessage("user", prompt) }, maxTokens: 400, ct);

        try
        {
            // Models sometimes wrap JSON in ``` fences - cut to the outermost braces.
            var start = raw.IndexOf('{');
            var end = raw.LastIndexOf('}');
            var json = raw[start..(end + 1)];
            var fb = JsonSerializer.Deserialize<FeedbackResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            _logger.LogInformation("Feedback: isCorrect={Ok}, issues={N}", fb?.IsCorrect, fb?.Issues?.Count);
            return fb;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Feedback: could not parse model output: {Raw}", raw);
            return null;
        }
    }

    // Shared HTTP call to the Anthropic Messages API; returns the concatenated text blocks.
    private async Task<string> SendAsync(string system, IEnumerable<ChatMessage> messages, int maxTokens, CancellationToken ct)
    {
        var body = new
        {
            model = _options.Model,
            max_tokens = maxTokens,
            system,
            messages = messages.Select(m => new { role = m.Role, content = m.Content })
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-api-key", _options.ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        using var response = await _http.SendAsync(request, ct);
        var json = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            // Log the API's error text, but do not leak it to the browser.
            _logger.LogError("Anthropic API failed: {Status} {Body}", (int)response.StatusCode, json);
            throw new InvalidOperationException($"Anthropic API returned {(int)response.StatusCode}");
        }

        var parsed = JsonSerializer.Deserialize<AnthropicResponse>(json)
                     ?? throw new InvalidOperationException("Empty response from Anthropic");
        return string.Concat(parsed.Content.Where(c => c.Type == "text").Select(c => c.Text));
    }

    // Minimal shape of the API response - we only read the text blocks.
    private sealed record AnthropicResponse([property: JsonPropertyName("content")] List<ContentBlock> Content);
    private sealed record ContentBlock(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("text")] string? Text);
}
