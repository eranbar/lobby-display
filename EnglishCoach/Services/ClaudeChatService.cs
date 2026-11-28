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

    /// <summary>Sends the conversation to Claude and returns the reply text.</summary>
    public async Task<string> GetReplyAsync(IReadOnlyList<ChatMessage> history, CancellationToken ct)
    {
        _logger.LogInformation("Sending {Count} message(s) to model {Model}", history.Count, _options.Model);

        var body = new
        {
            model = _options.Model,
            max_tokens = 300,          // replies are short, so cap the cost
            system = SystemPrompt,
            messages = history.Select(m => new { role = m.Role, content = m.Content })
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
        var reply = string.Concat(parsed.Content.Where(c => c.Type == "text").Select(c => c.Text));

        _logger.LogInformation("Reply received ({Chars} chars)", reply.Length);
        return reply;
    }

    // Minimal shape of the API response - we only read the text blocks.
    private sealed record AnthropicResponse([property: JsonPropertyName("content")] List<ContentBlock> Content);
    private sealed record ContentBlock(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("text")] string? Text);
}
