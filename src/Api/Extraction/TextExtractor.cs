using PaPack.Api.Evaluation;

namespace PaPack.Api.Extraction;

public enum ExtractionStatus
{
    Read,
    NoText,
    Unsupported,
    TooLarge,
    Unavailable,
}

/// <param name="Note">Why a backup reader was used, or other facts about the read, for the decisions list.</param>
public sealed record ExtractionResult(ExtractionStatus Status, string? Text, string Origin, string? Error, string? Note = null);

/// <summary>
/// Turns an uploaded or printed file into fax text.
/// 1. The PDF text layer the desk itself writes (unchanged behavior, free, instant).
/// 2. Gemini transcription for scanned PDFs and images, then local Tesseract OCR when Gemini cannot read it
///    (see <see cref="FallbackTranscriber"/>).
/// When neither reader is available, a scan gets the same "no text layer" answer as before.
/// </summary>
public sealed class TextExtractor(ITextTranscriber transcriber)
{
    public const string TextLayer = "text-layer";
    public const string Gemini = "gemini";
    public const string Tesseract = "tesseract";

    public static bool IsTranscribed(string? origin) => origin is Gemini or Tesseract;

    // Inline Gemini requests are capped at about 20 MB. Base64 adds a third, so keep files under 14 MB.
    public const int MaxBytes = 14 * 1024 * 1024;

    private const string NoTextMessage = "This file has no text layer and could not be read. Paste the text.";

    public async Task<ExtractionResult> ExtractAsync(byte[] content, CancellationToken cancellationToken)
    {
        var text = PdfPlainText.Read(content);
        if (text is not null)
        {
            return new ExtractionResult(ExtractionStatus.Read, text, TextLayer, null);
        }

        if (content.Length > MaxBytes)
        {
            return new ExtractionResult(ExtractionStatus.TooLarge, null, Gemini, "This file is larger than 14 MB. Scan it at a lower resolution or split it.");
        }

        var mimeType = Sniff(content);
        if (mimeType is null)
        {
            var message = IsTiff(content)
                ? "TIFF scans are not supported. Save the scan as PDF, PNG or JPEG."
                : "Upload a PDF, PNG, JPEG or WebP file, or paste the text.";
            return new ExtractionResult(ExtractionStatus.Unsupported, null, Gemini, message);
        }

        var transcription = await transcriber.TranscribeAsync(content, mimeType, cancellationToken);
        return transcription.Status switch
        {
            TranscriptionStatus.Read when !TranscriptNotes.OnlyUnreadable(transcription.Text!) =>
                new ExtractionResult(ExtractionStatus.Read, transcription.Text, transcription.Engine ?? Gemini, null, transcription.Detail),
            TranscriptionStatus.Unavailable =>
                new ExtractionResult(ExtractionStatus.Unavailable, null, Gemini, $"The scan could not be read right now. {transcription.Detail} Try again, or paste the text.".Replace("  ", " ")),
            _ => new ExtractionResult(ExtractionStatus.NoText, null, Gemini, NoTextMessage),
        };
    }

    /// <summary>Picks the MIME type from the file's first bytes. Client-supplied content types are not trusted.</summary>
    public static string? Sniff(byte[] content)
    {
        if (StartsWith(content, "%PDF"u8) || IndexOf(content, "%PDF"u8, 1024) >= 0)
        {
            return "application/pdf";
        }

        if (StartsWith(content, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (StartsWith(content, [0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (content.Length >= 12 && StartsWith(content, "RIFF"u8) && content.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }

    private static bool IsTiff(byte[] content) =>
        StartsWith(content, [0x49, 0x49, 0x2A, 0x00]) || StartsWith(content, [0x4D, 0x4D, 0x00, 0x2A]);

    private static bool StartsWith(byte[] content, ReadOnlySpan<byte> prefix) =>
        content.Length >= prefix.Length && content.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    private static int IndexOf(byte[] content, ReadOnlySpan<byte> value, int within) =>
        content.AsSpan(0, Math.Min(content.Length, within)).IndexOf(value);
}
