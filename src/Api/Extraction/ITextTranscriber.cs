namespace PaPack.Api.Extraction;

public interface ITextTranscriber
{
    /// <summary>Transcribes a scanned document or image to plain text, line by line.</summary>
    Task<Transcription> TranscribeAsync(byte[] content, string mimeType, CancellationToken cancellationToken);
}

public enum TranscriptionStatus
{
    Read,
    NotConfigured,
    Empty,
    Unavailable,
}

/// <param name="Engine">Which reader produced the text: "gemini" or "tesseract".</param>
public sealed record Transcription(TranscriptionStatus Status, string? Text = null, string? Detail = null, string? Engine = null);
