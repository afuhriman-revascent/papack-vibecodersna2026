using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PaPack.Api.Evaluation;
using PaPack.Api.Extraction;

namespace PaPack.Tests;

public class TextExtractionTests
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public async Task Desk_pdf_is_read_without_calling_gemini()
    {
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "should not be used"));
        var result = await new TextExtractor(transcriber).ExtractAsync(PdfPlainText.Write("Please schedule CPT 72148."), CancellationToken.None);

        Assert.Equal(ExtractionStatus.Read, result.Status);
        Assert.Equal(TextExtractor.TextLayer, result.Origin);
        Assert.Equal("Please schedule CPT 72148.", result.Text);
        Assert.Equal(0, transcriber.Calls);
    }

    [Fact]
    public async Task Scanned_pdf_is_transcribed_and_passed_on_unchanged()
    {
        var transcript = "FAX\nNPI:\nPlease schedule MRI knee CPT 73721.";
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, transcript));
        var scan = File.ReadAllBytes(Path.Combine(Root(), "samples", "scanned-no-text.pdf"));

        var result = await new TextExtractor(transcriber).ExtractAsync(scan, CancellationToken.None);

        Assert.Equal(ExtractionStatus.Read, result.Status);
        Assert.Equal(TextExtractor.Gemini, result.Origin);
        Assert.Equal(transcript, result.Text);
        Assert.Equal("application/pdf", transcriber.LastMimeType);
    }

    [Fact]
    public async Task Png_is_sent_as_an_image()
    {
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "CPT 70486"));
        await new TextExtractor(transcriber).ExtractAsync([.. PngHeader, 1, 2, 3], CancellationToken.None);

        Assert.Equal("image/png", transcriber.LastMimeType);
    }

    [Theory]
    [InlineData(TranscriptionStatus.NotConfigured, ExtractionStatus.NoText)]
    [InlineData(TranscriptionStatus.Empty, ExtractionStatus.NoText)]
    [InlineData(TranscriptionStatus.Unavailable, ExtractionStatus.Unavailable)]
    public async Task Scan_that_cannot_be_transcribed_keeps_a_clear_status(TranscriptionStatus transcription, ExtractionStatus expected)
    {
        var scan = File.ReadAllBytes(Path.Combine(Root(), "samples", "scanned-no-text.pdf"));
        var result = await new TextExtractor(new FakeTranscriber(new Transcription(transcription))).ExtractAsync(scan, CancellationToken.None);

        Assert.Equal(expected, result.Status);
        Assert.Null(result.Text);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Transcript_that_is_only_unreadable_marks_is_no_text()
    {
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "[unreadable]\n[unreadable]"));
        var result = await new TextExtractor(transcriber).ExtractAsync([.. PngHeader, 0], CancellationToken.None);

        Assert.Equal(ExtractionStatus.NoText, result.Status);
    }

    [Fact]
    public async Task Tiff_is_unsupported_and_never_sent()
    {
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "x"));
        var result = await new TextExtractor(transcriber).ExtractAsync([0x49, 0x49, 0x2A, 0x00, 8, 0, 0, 0], CancellationToken.None);

        Assert.Equal(ExtractionStatus.Unsupported, result.Status);
        Assert.Contains("TIFF", result.Error);
        Assert.Equal(0, transcriber.Calls);
    }

    [Fact]
    public async Task Oversized_file_is_refused_before_it_is_sent()
    {
        var transcriber = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "x"));
        var big = new byte[TextExtractor.MaxBytes + 1];
        PngHeader.CopyTo(big, 0);

        var result = await new TextExtractor(transcriber).ExtractAsync(big, CancellationToken.None);

        Assert.Equal(ExtractionStatus.TooLarge, result.Status);
        Assert.Equal(0, transcriber.Calls);
    }

    [Fact]
    public void Notes_flag_misread_values_and_leave_good_ones_alone()
    {
        var good = TranscriptNotes.For("NPI: 1497758544\nPlease schedule CPT code 72148.\nICD-10: M54.50 low back pain");
        Assert.Single(good); // only the "transcribed by Gemini" note

        var bad = TranscriptNotes.For("NPI: 1497758545\nCPT 7214B\nICD-10: 54.50\nMember ID: [unreadable]");
        Assert.Contains(bad, note => note.Sentence.Contains("1497758545") && note.Sentence.Contains("check digit"));
        Assert.Contains(bad, note => note.Sentence.Contains("CPT 7214B"));
        Assert.Contains(bad, note => note.Sentence.Contains("ICD-10 54.50"));
        Assert.Contains(bad, note => note.Sentence.Contains("1 part was unreadable"));
        Assert.All(bad, note => Assert.Equal("transcript", note.Kind));
    }

    [Theory]
    [InlineData("1497758544", true)]
    [InlineData("1234567893", true)]
    [InlineData("1497758545", false)]
    [InlineData("149775854", false)]
    public void Npi_check_digit(string npi, bool valid) => Assert.Equal(valid, TranscriptNotes.NpiCheckDigitIsValid(npi));

    [Fact]
    public async Task Engine_puts_transcript_notes_first_and_keeps_the_verdict()
    {
        var root = Root();
        var rules = new RuleCatalog(Path.Combine(root, "rules"));
        var text = File.ReadAllText(Path.Combine(root, "samples", "ct-head.txt"));
        var engine = new ReferralEngine();
        var notes = TranscriptNotes.For(text);

        var plain = await engine.EvaluateAsync(text, rules.Rules, new NoJudge(), "paste", null, null, CancellationToken.None);
        var noted = await engine.EvaluateAsync(text, rules.Rules, new NoJudge(), "paste", null, null, CancellationToken.None, notes);

        Assert.Equal(plain.Verdict, noted.Verdict);
        Assert.Equal(plain.Criteria.Select(row => row.Status), noted.Criteria.Select(row => row.Status));
        Assert.Equal(notes, noted.Decisions.Take(notes.Count));
        Assert.Equal(plain.Decisions, noted.Decisions.Skip(notes.Count));
    }

    [Fact]
    public async Task Gemini_without_credentials_is_not_configured_and_makes_no_call()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("No call expected."));
        var transcriber = new GeminiTranscriber(
            new HttpClient(handler),
            new FixedCredentials(null),
            new ConfigurationBuilder().Build(),
            NullLogger<GeminiTranscriber>.Instance);

        var result = await transcriber.TranscribeAsync([1, 2, 3], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.NotConfigured, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Gemini_request_carries_key_model_and_file_and_answer_is_read()
    {
        string? body = null;
        var handler = new FakeHandler(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/test-flash:generateContent", request.RequestUri!.ToString());
            Assert.Equal("test-key", request.Headers.GetValues("x-goog-api-key").Single());
            body = request.Content!.ReadAsStringAsync().Result;
            return Json("""
                {"candidates":[{"content":{"parts":[
                  {"text":"thinking...","thought":true},
                  {"text":"```\nFAX\nNPI: 1497758544\n"},
                  {"text":"CPT 72148\n```"}
                ]}}]}
                """);
        });

        var result = await Transcriber(handler).TranscribeAsync([1, 2, 3], "application/pdf", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.Read, result.Status);
        Assert.Equal("FAX\nNPI: 1497758544\nCPT 72148", result.Text);
        Assert.Contains("\"inlineData\"", body);
        Assert.Contains("\"mimeType\":\"application/pdf\"", body);
        Assert.Contains("\"data\":\"AQID\"", body);
        Assert.Contains("\"temperature\":0", body);
    }

    [Fact]
    public async Task Gemini_blocked_answer_is_empty()
    {
        var handler = new FakeHandler(_ => Json("""{"promptFeedback":{"blockReason":"OTHER"}}"""));

        var result = await Transcriber(handler).TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.Empty, result.Status);
    }

    [Fact]
    public async Task Gemini_outage_is_retried_once_then_unavailable()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return response;
        });

        var result = await Transcriber(handler).TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.Unavailable, result.Status);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task Gemini_bad_key_is_not_retried()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        var result = await Transcriber(handler).TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.Unavailable, result.Status);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Fallback_keeps_gemini_when_it_reads_the_scan()
    {
        var gemini = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "CPT 72148", Engine: TextExtractor.Gemini));
        var tesseract = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "should not be used", Engine: TextExtractor.Tesseract));

        var result = await Fallback(gemini, tesseract).TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(TextExtractor.Gemini, result.Engine);
        Assert.Equal(0, tesseract.Calls);
    }

    [Fact]
    public async Task Fallback_uses_tesseract_when_gemini_rejects_and_says_why()
    {
        var gemini = new FakeTranscriber(new Transcription(TranscriptionStatus.Unavailable, Detail: "Gemini rejected the request (401: API key not valid.)."));
        var tesseract = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "NPI: 1497758544", Engine: TextExtractor.Tesseract));

        var result = await Fallback(gemini, tesseract).TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.Read, result.Status);
        Assert.Equal(TextExtractor.Tesseract, result.Engine);
        Assert.Equal("NPI: 1497758544", result.Text);
        Assert.Contains("401", result.Detail);
        Assert.Contains("local OCR (Tesseract)", result.Detail);
    }

    [Theory]
    [InlineData(TranscriptionStatus.NotConfigured, TranscriptionStatus.NotConfigured, TranscriptionStatus.NotConfigured)]
    [InlineData(TranscriptionStatus.Unavailable, TranscriptionStatus.Empty, TranscriptionStatus.Unavailable)]
    [InlineData(TranscriptionStatus.NotConfigured, TranscriptionStatus.Unavailable, TranscriptionStatus.Unavailable)]
    [InlineData(TranscriptionStatus.Empty, TranscriptionStatus.Empty, TranscriptionStatus.Empty)]
    [InlineData(TranscriptionStatus.NotConfigured, TranscriptionStatus.Empty, TranscriptionStatus.Empty)]
    public async Task Fallback_when_neither_reads(TranscriptionStatus gemini, TranscriptionStatus tesseract, TranscriptionStatus expected)
    {
        var result = await Fallback(new FakeTranscriber(new Transcription(gemini)), new FakeTranscriber(new Transcription(tesseract)))
            .TranscribeAsync([1], "image/png", CancellationToken.None);

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task Extractor_reports_tesseract_origin_and_the_reason()
    {
        var gemini = new FakeTranscriber(new Transcription(TranscriptionStatus.NotConfigured));
        var tesseract = new FakeTranscriber(new Transcription(TranscriptionStatus.Read, "CPT 73721", Engine: TextExtractor.Tesseract));
        var scan = File.ReadAllBytes(Path.Combine(Root(), "samples", "scanned-no-text.pdf"));

        var result = await new TextExtractor(Fallback(gemini, tesseract)).ExtractAsync(scan, CancellationToken.None);

        Assert.Equal(ExtractionStatus.Read, result.Status);
        Assert.Equal(TextExtractor.Tesseract, result.Origin);
        Assert.Contains("Gemini is not configured", result.Note);
        Assert.True(TextExtractor.IsTranscribed(result.Origin));
    }

    [Fact]
    public async Task Tesseract_that_is_not_installed_is_not_configured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Tesseract:Path"] = "/nonexistent/tesseract-for-tests" })
            .Build();
        var tesseract = new TesseractTranscriber(configuration, NullLogger<TesseractTranscriber>.Instance);

        var result = await tesseract.TranscribeAsync([.. PngHeader, 0], "image/png", CancellationToken.None);

        Assert.Equal(TranscriptionStatus.NotConfigured, result.Status);
    }

    [Fact]
    public void Tesseract_output_is_tidied()
    {
        Assert.Equal("FAX\nNPI: 1497758544\n\nPage two", TesseractTranscriber.Clean("FAX   \r\nNPI: 1497758544\n\n\n\f\nPage two\n\f"));
    }

    [Fact]
    public void Notes_name_local_ocr_and_carry_the_fallback_reason()
    {
        var notes = TranscriptNotes.For("CPT 72148", TextExtractor.Tesseract, "Gemini is not configured, so local OCR (Tesseract) read this scan.");

        Assert.Contains("Tesseract", notes[0].Sentence);
        Assert.Contains(notes, note => note.Sentence.StartsWith("Gemini is not configured", StringComparison.Ordinal));
    }

    private static FallbackTranscriber Fallback(ITextTranscriber gemini, ITextTranscriber tesseract) =>
        new(gemini, tesseract, NullLogger<FallbackTranscriber>.Instance);

    private static GeminiTranscriber Transcriber(FakeHandler handler) =>
        new(
            new HttpClient(handler),
            new FixedCredentials(new GeminiSettings("test-key", "test-flash")),
            new ConfigurationBuilder().Build(),
            NullLogger<GeminiTranscriber>.Instance);

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "rules", "low-back-004.json")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root was not found.");
    }

    private sealed class FakeTranscriber(Transcription answer) : ITextTranscriber
    {
        public int Calls { get; private set; }
        public string? LastMimeType { get; private set; }

        public Task<Transcription> TranscribeAsync(byte[] content, string mimeType, CancellationToken cancellationToken)
        {
            Calls++;
            LastMimeType = mimeType;
            return Task.FromResult(answer);
        }
    }

    private sealed class FixedCredentials(GeminiSettings? settings) : IGeminiCredentials
    {
        public Task<GeminiSettings?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
    }

    private sealed class NoJudge : IClinicalJudge
    {
        public Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
            IReadOnlyList<ClinicalQuestion> questions,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, ClinicalJudgment>>(new Dictionary<string, ClinicalJudgment>());
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }
}
