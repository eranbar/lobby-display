using EnglishCoach.Options;
using Microsoft.Extensions.Options;

namespace EnglishCoach.Services;

/// <summary>
/// Exchanges our secret Azure key for a short-lived (~10 min) token.
/// The browser uses the token, so the real key never leaves the server.
/// </summary>
public sealed class AzureSpeechTokenService
{
    private readonly HttpClient _http;
    private readonly AzureSpeechOptions _options;
    private readonly ILogger<AzureSpeechTokenService> _logger;

    public AzureSpeechTokenService(HttpClient http, IOptions<AzureSpeechOptions> options, ILogger<AzureSpeechTokenService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;
    public string Region => _options.Region;

    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        _logger.LogInformation("Requesting Azure Speech token for region {Region}", _options.Region);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://{_options.Region}.api.cognitive.microsoft.com/sts/v1.0/issueToken");
        request.Headers.Add("Ocp-Apim-Subscription-Key", _options.Key);

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Azure token request failed: {Status}", (int)response.StatusCode);
            throw new InvalidOperationException($"Azure returned {(int)response.StatusCode}");
        }
        return await response.Content.ReadAsStringAsync(ct);
    }
}
