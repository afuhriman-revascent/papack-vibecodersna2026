using System.Net;
using System.Text;
using System.Text.Json;

namespace PaPack.Api.Extraction;

/// <summary>
/// Sends a scan to the Gemini API (generateContent) and returns a verbatim transcript.
/// Gemini only transcribes. The rule files still decide every verdict and cite every line.
/// </summary>
public sealed class GeminiTranscriber(HttpClient http, IGeminiCredentials credentials, IConfiguration configuration, ILogger<GeminiTranscriber> logger)
    : ITextTranscriber
{
    public const string Prompt =
        """
        Transcribe this scanned medical document exactly as written.
        Rules:
        - Output plain text only. No Markdown, no code fences, no commentary.
        - Keep the original line breaks and reading order. One output line per printed line.
        - Copy every character as it appears, including labels such as NPI, CPT, ICD-10, Member ID, names, dates and phone numbers.
        - Do not correct, complete, normalize, reformat or guess anything. Do not add a value that is not on the page.
        - If a field label has no value on the page, keep the label and leave the value empty.
        - Write [unreadable] for any word or value you cannot read with confidence.
        - If the page has no readable text, output nothing.
        """;

    private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/";
    private const int Attempts = 2;

    public async Task<Transcription> TranscribeAsync(byte[] content, string mimeType, CancellationToken cancellationToken)
    {
        var settings = await credentials.GetAsync(cancellationToken);
        if (settings is null)
        {
            return new Transcription(TranscriptionStatus.NotConfigured);
        }

        var configured = configuration["GEMINI_TIMEOUT_SECONDS"] ?? configuration["Gemini:TimeoutSeconds"];
        var perAttempt = TimeSpan.FromSeconds(int.TryParse(configured, out var seconds) && seconds > 0 ? seconds : 30);
        var body = JsonSerializer.Serialize(new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = Prompt },
                        new { inlineData = new { mimeType, data = Convert.ToBase64String(content) } },
                    },
                },
            },
            generationConfig = new { temperature = 0 },
        });

        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(perAttempt);
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{Endpoint}{Uri.EscapeDataString(settings.Model)}:generateContent");
                request.Headers.TryAddWithoutValidation("x-goog-api-key", settings.ApiKey);
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                response = await http.SendAsync(request, timeout.Token);
            }
            catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogWarning("Gemini call failed on attempt {Attempt}: {Reason}", attempt, exception.GetType().Name);
                if (attempt < Attempts)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                    continue;
                }

                return new Transcription(TranscriptionStatus.Unavailable, Detail: "Gemini did not answer in time.");
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                {
                    logger.LogWarning("Gemini returned {Status} on attempt {Attempt}.", (int)response.StatusCode, attempt);
                    if (attempt < Attempts)
                    {
                        await Task.Delay(RetryDelay(response), cancellationToken);
                        continue;
                    }

                    return new Transcription(TranscriptionStatus.Unavailable, Detail: $"Gemini returned {(int)response.StatusCode}.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    // 400, 401, 403, 404: a bad key, a bad model id or a rejected file. Retrying will not help.
                    // Google's error message names the cause. It does not repeat the key.
                    var reason = ErrorMessage(await response.Content.ReadAsStringAsync(cancellationToken));
                    logger.LogWarning("Gemini rejected the request with {Status}: {Reason}", (int)response.StatusCode, reason ?? "(no message)");
                    return new Transcription(
                        TranscriptionStatus.Unavailable,
                        Detail: $"Gemini rejected the request ({(int)response.StatusCode}{(reason is null ? "" : ": " + reason)}). Check the key and model id.");
                }

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                var text = ReadText(json);
                return string.IsNullOrWhiteSpace(text)
                    ? new Transcription(TranscriptionStatus.Empty)
                    : new Transcription(TranscriptionStatus.Read, text, Engine: TextExtractor.Gemini);
            }
        }

        return new Transcription(TranscriptionStatus.Unavailable);
    }

    /// <summary>Joins the text parts of the first candidate. Returns null when the answer was blocked or empty.</summary>
    public static string? ReadText(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("candidates", out var candidates)
            || candidates.ValueKind != JsonValueKind.Array
            || candidates.GetArrayLength() == 0)
        {
            return null;
        }

        var first = candidates[0];
        if (!first.TryGetProperty("content", out var contentElement) || !contentElement.TryGetProperty("parts", out var parts))
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            // Thinking models can return thought parts. Only the answer is transcript.
            if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (part.TryGetProperty("text", out var text))
            {
                builder.Append(text.GetString());
            }
        }

        return Clean(builder.ToString());
    }

    /// <summary>Reads error.message from a Google API error body, shortened for logs and the desk.</summary>
    public static string? ErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("message", out var message)
                && message.GetString() is { Length: > 0 } text)
            {
                text = text.Replace('\n', ' ').Trim();
                return text.Length <= 240 ? text : text[..240] + "...";
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string? Clean(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        // Drop a Markdown fence if the model added one despite the prompt.
        if (lines.Count > 0 && lines[0].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            lines.RemoveAt(0);
        }

        if (lines.Count > 0 && lines[^1].Trim() == "```")
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var cleaned = string.Join('\n', lines).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static TimeSpan RetryDelay(HttpResponseMessage response)
    {
        var after = response.Headers.RetryAfter?.Delta;
        return after is { } delta && delta > TimeSpan.Zero && delta <= TimeSpan.FromSeconds(10) ? delta : TimeSpan.FromSeconds(2);
    }
}
