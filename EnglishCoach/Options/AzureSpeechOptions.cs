namespace EnglishCoach.Options;

/// <summary>
/// Settings for Azure AI Speech (pronunciation scoring). Optional:
/// if Key is empty the app falls back to the browser's speech recognition (no scoring).
/// </summary>
public sealed class AzureSpeechOptions
{
    public const string SectionName = "AzureSpeech";

    /// <summary>Secret key - set with user-secrets, never in appsettings.json.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Azure region of your Speech resource, e.g. "westeurope".</summary>
    public string Region { get; init; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Key) && !string.IsNullOrWhiteSpace(Region);
}
