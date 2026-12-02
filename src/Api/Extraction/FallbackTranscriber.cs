namespace PaPack.Api.Extraction;

/// <summary>
/// Tries the primary reader (Gemini) and, when it cannot read the scan, the backup (local Tesseract OCR).
/// The reason Gemini failed travels with the backup's text, so staff can see why OCR was used.
/// </summary>
public sealed class FallbackTranscriber(ITextTranscriber primary, ITextTranscriber backup, ILogger<FallbackTranscriber> logger)
    : ITextTranscriber
{
    public async Task<Transcription> TranscribeAsync(byte[] content, string mimeType, CancellationToken cancellationToken)
    {
        var first = await primary.TranscribeAsync(content, mimeType, cancellationToken);
        if (first.Status == TranscriptionStatus.Read)
        {
            logger.LogInformation("Text extraction used Gemini.");
            return first;
        }

        var second = await backup.TranscribeAsync(content, mimeType, cancellationToken);
        if (second.Status == TranscriptionStatus.Read)
        {
            logger.LogInformation("Text extraction used Tesseract (local OCR). Gemini status: {Status}.", first.Status);
            var reason = first.Status switch
            {
                TranscriptionStatus.NotConfigured => "Gemini is not configured, so local OCR (Tesseract) read this scan.",
                TranscriptionStatus.Empty => "Gemini found no text, so local OCR (Tesseract) read this scan.",
                _ => string.IsNullOrWhiteSpace(first.Detail)
                    ? "Gemini could not read this scan, so local OCR (Tesseract) read it."
                    : $"Gemini could not read this scan, so local OCR (Tesseract) read it. Gemini said: {first.Detail.Trim()}",
            };
            return second with { Detail = string.IsNullOrWhiteSpace(second.Detail) ? reason : $"{reason} {second.Detail}" };
        }

        logger.LogWarning(
            "Text extraction failed. Gemini status: {GeminiStatus}. Tesseract status: {TesseractStatus}.",
            first.Status,
            second.Status);

        // Neither read it. An outage is worth retrying later. Otherwise there is simply no text.
        if (first.Status == TranscriptionStatus.Unavailable || second.Status == TranscriptionStatus.Unavailable)
        {
            return new Transcription(TranscriptionStatus.Unavailable, Detail: first.Detail ?? second.Detail);
        }

        return first.Status == TranscriptionStatus.NotConfigured && second.Status == TranscriptionStatus.NotConfigured
            ? new Transcription(TranscriptionStatus.NotConfigured)
            : new Transcription(TranscriptionStatus.Empty);
    }
}
