using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace PaPack.Api.Extraction;

/// <summary>
/// Local OCR with Tesseract. The backup reader when Gemini cannot read a scan.
/// Scanned PDFs are rendered to PNG pages with Poppler's pdftoppm, then each page is read by tesseract.
/// Both tools are installed in the API image. Without them this reader is not configured.
/// </summary>
public sealed class TesseractTranscriber(IConfiguration configuration, ILogger<TesseractTranscriber> logger) : ITextTranscriber
{
    private readonly SemaphoreSlim _probe = new(1, 1);
    private bool? _available;

    private string Tesseract => configuration["TESSERACT_PATH"] ?? configuration["Tesseract:Path"] ?? "tesseract";
    private string PdfToPpm => configuration["PDFTOPPM_PATH"] ?? configuration["Tesseract:PdfToPpmPath"] ?? "pdftoppm";
    private string PdfInfo => configuration["PDFINFO_PATH"] ?? configuration["Tesseract:PdfInfoPath"] ?? "pdfinfo";
    private string Language => configuration["TESSERACT_LANGUAGE"] ?? configuration["Tesseract:Language"] ?? "eng";
    private int Dpi => Number("TESSERACT_DPI", "Tesseract:Dpi", 300);
    private int MaxPages => Number("TESSERACT_MAX_PAGES", "Tesseract:MaxPages", 10);
    private TimeSpan Timeout => TimeSpan.FromSeconds(Number("TESSERACT_TIMEOUT_SECONDS", "Tesseract:TimeoutSeconds", 60));

    public async Task<Transcription> TranscribeAsync(byte[] content, string mimeType, CancellationToken cancellationToken)
    {
        if (!await IsAvailableAsync(cancellationToken))
        {
            return new Transcription(TranscriptionStatus.NotConfigured, Detail: "Local OCR (Tesseract) is not installed.");
        }

        var folder = Path.Combine(Path.GetTempPath(), "papack-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(Timeout);
        try
        {
            var input = Path.Combine(folder, "input" + Extension(mimeType));
            await File.WriteAllBytesAsync(input, content, budget.Token);

            string? truncated = null;
            List<string> pages;
            if (mimeType == "application/pdf")
            {
                var total = await PageCountAsync(input, budget.Token);
                if (total is int count && count > MaxPages)
                {
                    truncated = $"Only the first {MaxPages} of {count} pages were read.";
                }

                var render = await RunAsync(PdfToPpm, ["-r", Dpi.ToString(), "-png", "-l", MaxPages.ToString(), input, Path.Combine(folder, "page")], budget.Token);
                if (render.ExitCode != 0)
                {
                    logger.LogWarning("pdftoppm could not render the PDF: {Error}", Short(render.Error));
                    return new Transcription(TranscriptionStatus.Empty, Detail: "The PDF could not be rendered for OCR.", Engine: TextExtractor.Tesseract);
                }

                pages = Directory.EnumerateFiles(folder, "page-*.png").OrderBy(PageNumber).ToList();
            }
            else
            {
                pages = [input];
            }

            if (pages.Count == 0)
            {
                return new Transcription(TranscriptionStatus.Empty, Engine: TextExtractor.Tesseract);
            }

            // One tesseract process per page, a few at a time. Each is limited to one thread (OMP_THREAD_LIMIT).
            using var gate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount, 1, 4));
            var texts = await Task.WhenAll(pages.Select(async page =>
            {
                await gate.WaitAsync(budget.Token);
                try
                {
                    var result = await RunAsync(Tesseract, [page, "stdout", "-l", Language, "--psm", "3"], budget.Token);
                    if (result.ExitCode != 0)
                    {
                        logger.LogWarning("tesseract failed on a page: {Error}", Short(result.Error));
                        return "";
                    }

                    return result.Output;
                }
                finally
                {
                    gate.Release();
                }
            }));

            var text = Clean(string.Join("\n", texts));
            return text.Length == 0
                ? new Transcription(TranscriptionStatus.Empty, Engine: TextExtractor.Tesseract)
                : new Transcription(TranscriptionStatus.Read, text, truncated, TextExtractor.Tesseract);
        }
        catch (Win32Exception exception)
        {
            logger.LogWarning("A local OCR tool could not start: {Reason}", exception.Message);
            return new Transcription(TranscriptionStatus.NotConfigured, Detail: "A local OCR tool is missing.", Engine: TextExtractor.Tesseract);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Local OCR stopped after {Seconds} seconds.", (int)Timeout.TotalSeconds);
            return new Transcription(TranscriptionStatus.Unavailable, Detail: "Local OCR took too long.", Engine: TextExtractor.Tesseract);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Removes Tesseract's page breaks and trailing spaces, and collapses runs of blank lines.</summary>
    public static string Clean(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\f', '\n').Split('\n').Select(line => line.TrimEnd());
        var joined = string.Join('\n', lines);
        return Regex.Replace(joined, @"\n{3,}", "\n\n", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Trim();
    }

    private async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        if (_available is bool known)
        {
            return known;
        }

        await _probe.WaitAsync(cancellationToken);
        try
        {
            if (_available is bool again)
            {
                return again;
            }

            try
            {
                var version = await RunAsync(Tesseract, ["--version"], cancellationToken);
                _available = version.ExitCode == 0;
            }
            catch (Win32Exception)
            {
                _available = false; // not installed, for example when the API runs outside Docker
            }

            if (_available == false)
            {
                logger.LogInformation("Local OCR is off. {Tesseract} was not found.", Tesseract);
            }

            return _available.Value;
        }
        finally
        {
            _probe.Release();
        }
    }

    private async Task<int?> PageCountAsync(string pdf, CancellationToken cancellationToken)
    {
        try
        {
            var info = await RunAsync(PdfInfo, [pdf], cancellationToken);
            var match = Regex.Match(info.Output, @"^Pages:\s+(\d+)", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            return match.Success ? int.Parse(match.Groups[1].Value) : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string file, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo
        {
            FileName = file,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["OMP_THREAD_LIMIT"] = "1";
        using var process = Process.Start(start) ?? throw new Win32Exception($"Could not start {file}.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            throw;
        }

        return (process.ExitCode, await output, await error);
    }

    private int Number(string environment, string setting, int fallback)
    {
        var value = configuration[environment] ?? configuration[setting];
        return int.TryParse(value, out var number) && number > 0 ? number : fallback;
    }

    private static int PageNumber(string path)
    {
        var digits = Regex.Match(Path.GetFileNameWithoutExtension(path), @"(\d+)$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return digits.Success ? int.Parse(digits.Groups[1].Value) : 0;
    }

    private static string Extension(string mimeType) => mimeType switch
    {
        "application/pdf" => ".pdf",
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/webp" => ".webp",
        _ => ".bin",
    };

    private static string Short(string text) => text.Length <= 240 ? text.Trim() : text[..240].Trim() + "...";
}
