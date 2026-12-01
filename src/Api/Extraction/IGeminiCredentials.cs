namespace PaPack.Api.Extraction;

/// <summary>
/// Supplies the Gemini API key and model id.
/// Placeholder: the shipped implementation reads configuration. To use Google Cloud Secret Manager,
/// add a class that fetches the secret and register it in Program.cs instead of
/// <see cref="ConfigurationGeminiCredentials"/>. Nothing else has to change.
/// </summary>
public interface IGeminiCredentials
{
    Task<GeminiSettings?> GetAsync(CancellationToken cancellationToken);
}

public sealed record GeminiSettings(string ApiKey, string Model);

/// <summary>
/// Reads <c>GEMINI_API_KEY</c> and <c>GEMINI_MODEL</c> (environment variables), or
/// <c>Gemini:ApiKey</c> and <c>Gemini:Model</c> from any other configuration source.
/// Both must be set. Otherwise scan reading is not configured and scans get the
/// "no text layer" answer, the same as before this feature.
/// </summary>
public sealed class ConfigurationGeminiCredentials(IConfiguration configuration) : IGeminiCredentials
{
    public Task<GeminiSettings?> GetAsync(CancellationToken cancellationToken)
    {
        var key = First(configuration["GEMINI_API_KEY"], configuration["Gemini:ApiKey"]);
        var model = First(configuration["GEMINI_MODEL"], configuration["Gemini:Model"]);
        return Task.FromResult(key is null || model is null ? null : new GeminiSettings(key, model));
    }

    private static string? First(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
