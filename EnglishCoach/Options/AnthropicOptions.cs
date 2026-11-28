using System.ComponentModel.DataAnnotations;

namespace EnglishCoach.Options;

/// <summary>
/// Strongly-typed settings for the Anthropic (Claude) API.
/// Bound from the "Anthropic" section of configuration.
/// </summary>
public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    /// <summary>Secret key. Never put it in appsettings.json - use user-secrets or env vars.</summary>
    [Required(ErrorMessage = "Anthropic:ApiKey is missing. Set it with 'dotnet user-secrets set'.")]
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>Model used for the conversation.</summary>
    [Required]
    public string Model { get; init; } = "claude-sonnet-5-5";
}
