namespace EnglishCoach.Models;

/// <summary>One message in the conversation. Role is "user" or "assistant".</summary>
public sealed record ChatMessage(string Role, string Content);

/// <summary>Request body for POST /chat. The browser sends the full history each time (server stays stateless).</summary>
public sealed record ChatRequest(List<ChatMessage> Messages);

/// <summary>Response body: the coach's reply text.</summary>
public sealed record ChatResponse(string Reply);

/// <summary>Request body for POST /feedback: what the user said, plus the coach's previous line for context.</summary>
public sealed record FeedbackRequest(string Text, string? Context);

/// <summary>
/// Language feedback on one spoken sentence.
/// IsCorrect=true means no real problems (Issues may then be empty).
/// </summary>
public sealed record FeedbackResponse(bool IsCorrect, string Corrected, List<string> Issues, string Better);
