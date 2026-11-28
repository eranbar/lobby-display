namespace EnglishCoach.Models;

/// <summary>One message in the conversation. Role is "user" or "assistant".</summary>
public sealed record ChatMessage(string Role, string Content);

/// <summary>Request body for POST /chat. The browser sends the full history each time (server stays stateless).</summary>
public sealed record ChatRequest(List<ChatMessage> Messages);

/// <summary>Response body: the coach's reply text.</summary>
public sealed record ChatResponse(string Reply);
