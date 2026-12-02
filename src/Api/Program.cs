using System.Text.Json;
using PaPack.Api.Evaluation;
using PaPack.Api.Extraction;
using PaPack.Api.Printing;
using PaPack.Api.Siim;

if (args.Contains("write-sample"))
{
    var repo = FindRoot(Directory.GetCurrentDirectory());
    foreach (var name in SamplePdfs.TextLayer)
    {
        var fax = File.ReadAllText(Path.Combine(repo, "samples", $"{name}.txt")).Replace("\r\n", "\n").Trim();
        File.WriteAllBytes(Path.Combine(repo, "samples", $"{name}.pdf"), PdfPlainText.Write(fax));
    }

    // A page with no text, standing in for an image-only scan. Intake answers 422 and the agent moves it to rejected.
    File.WriteAllBytes(Path.Combine(repo, "samples", $"{SamplePdfs.NoTextLayer}.pdf"), PdfPlainText.Write(""));
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Render (and similar hosts) give the port in PORT. Compose sets ASPNETCORE_URLS instead, which still wins.
var hostPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(hostPort) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{hostPort}");
}
builder.Services.AddHttpClient();

var root = FindRoot(builder.Environment.ContentRootPath);

// Keys can come from a .env file: the repo's own .env first, then a Render secret file at /etc/secrets/.env.
// A real environment variable or appsettings value always wins over the file. Values are never logged.
LoadDotEnv(builder.Configuration, [Path.Combine(root, ".env"), "/etc/secrets/.env"]);
var rulesPath = FirstExisting(builder.Configuration["Paths:Rules"], Path.Combine(root, "rules"));
var samplesPath = FirstExisting(builder.Configuration["Paths:Samples"], Path.Combine(root, "samples"));
var dataPath = FirstExisting(builder.Configuration["Paths:Data"], Path.Combine(root, "data"));
Directory.CreateDirectory(dataPath);

var catalog = new RuleCatalog(rulesPath);
var samples = JsonSerializer.Deserialize<List<SampleFax>>(
    File.ReadAllText(Path.Combine(samplesPath, "catalog.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
var engine = new ReferralEngine();
var prints = new PrintStore(dataPath);
var gate = new SemaphoreSlim(4, 4);

builder.Services.AddSingleton(catalog);
builder.Services.AddSingleton(engine);
builder.Services.AddSingleton(prints);
builder.Services.AddSingleton(samples);
builder.Services.AddSingleton(new SampleStatusCache(engine, catalog, samplesPath));
builder.Services.AddSingleton(gate);
builder.Services.AddHttpClient<SiimClient>();
builder.Services.AddHttpClient<IClinicalJudge, TypeSafeJudge>();
// Scan reading. Swap ConfigurationGeminiCredentials for a Secret Manager implementation when one exists.
builder.Services.AddSingleton<IGeminiCredentials, ConfigurationGeminiCredentials>();
// Gemini reads scans first. Local Tesseract OCR reads them when Gemini cannot.
builder.Services.AddHttpClient<GeminiTranscriber>(client => client.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<TesseractTranscriber>();
builder.Services.AddTransient<ITextTranscriber>(services => new FallbackTranscriber(
    services.GetRequiredService<GeminiTranscriber>(),
    services.GetRequiredService<TesseractTranscriber>(),
    services.GetRequiredService<ILogger<FallbackTranscriber>>()));
builder.Services.AddTransient<TextExtractor>();

var app = builder.Build();

// The single-image build (root Dockerfile) puts the Angular app in wwwroot, and the API serves it.
// The Compose API image has no wwwroot, so nginx keeps serving the app there and nothing changes.
var webRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
var servesWeb = File.Exists(Path.Combine(webRoot, "index.html"));
if (servesWeb)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/api/samples", async (List<SampleFax> sampleList, SampleStatusCache statusCache, IClinicalJudge judge, CancellationToken cancellationToken) =>
{
    var statuses = await statusCache.GetAsync(sampleList, judge, cancellationToken);
    return sampleList.Select(sample => new
    {
        sample.Id,
        sample.Title,
        sample.PatientId,
        sample.Demo,
        sample.Reply,
        Status = statuses.TryGetValue(sample.Id, out var status) ? status : null,
    });
});

app.MapGet("/api/samples/{id}", (string id, List<SampleFax> sampleList) =>
{
    var sample = sampleList.FirstOrDefault(item => item.Id == id);
    if (sample is null)
    {
        return Results.NotFound();
    }

    var text = File.ReadAllText(Path.Combine(samplesPath, sample.File));
    return Results.Ok(new { sample.Id, sample.Title, sample.PatientId, sample.PatientName, sample.Reply, text });
});

app.MapGet("/api/rules/{id}", (string id, RuleCatalog rules) =>
{
    var rule = rules.Find(id);
    return rule is null ? Results.NotFound() : Results.Text(rule.RawJson, "application/json");
});

app.MapPost("/api/evaluations", async (EvaluationRequest request, ReferralEngine referralEngine, RuleCatalog rules, IClinicalJudge judge, PrintStore store, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Text))
    {
        return Results.BadRequest(new { error = "Paste the fax text." });
    }

    var source = request.Source ?? "paste";
    var notes = TextExtractor.IsTranscribed(request.TextOrigin) ? TranscriptNotes.For(request.Text, request.TextOrigin, request.TextNote) : null;
    var trace = await referralEngine.EvaluateAsync(
        request.Text,
        rules.Rules,
        judge,
        source,
        request.OfficeName,
        request.PatientId,
        cancellationToken,
        notes);
    if (source == "office")
    {
        store.Remember(trace);
    }

    return Results.Ok(trace);
});

app.MapPost("/api/prints/{kind}", (string kind, EvaluationTrace trace, PrintStore store) =>
{
    if (kind is not ("gap" or "packet"))
    {
        return Results.BadRequest(new { error = "Print kind must be gap or packet." });
    }

    return Results.Text(store.Save(kind, trace), "text/html");
});

app.MapPost("/api/extract", async (HttpRequest request, TextExtractor extractor, CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Drop a PDF or image file." });
    }

    var form = await request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null)
    {
        return Results.BadRequest(new { error = "Drop a PDF or image file." });
    }

    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer, cancellationToken);
    var extraction = await extractor.ExtractAsync(buffer.ToArray(), cancellationToken);
    return extraction.Status == ExtractionStatus.Read
        ? Results.Ok(new { text = extraction.Text, origin = extraction.Origin, note = extraction.Note })
        : ExtractionFailure(extraction);
});

app.MapPost("/api/intake", async (HttpRequest request, ReferralEngine referralEngine, RuleCatalog rules, IClinicalJudge judge, PrintStore store, TextExtractor extractor, IConfiguration configuration, CancellationToken cancellationToken) =>
{
    var expected = configuration["INTAKE_TOKEN"];
    if (string.IsNullOrWhiteSpace(expected) || request.Headers["X-Intake-Token"] != expected)
    {
        return Results.Unauthorized();
    }

    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Send the print job as a file." });
    }

    var form = await request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null)
    {
        return Results.BadRequest(new { error = "The print job had no file." });
    }

    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer, cancellationToken);
    var extraction = await extractor.ExtractAsync(buffer.ToArray(), cancellationToken);
    if (extraction.Status != ExtractionStatus.Read)
    {
        return ExtractionFailure(extraction);
    }

    var text = extraction.Text!;
    var notes = TextExtractor.IsTranscribed(extraction.Origin) ? TranscriptNotes.For(text, extraction.Origin, extraction.Note) : null;
    var office = form["office"].ToString();
    var trace = await referralEngine.EvaluateAsync(text, rules.Rules, judge, "print", string.IsNullOrWhiteSpace(office) ? "Ordering office" : office, null, cancellationToken, notes);
    store.Remember(trace);
    return Results.Ok(trace);
});

app.MapGet("/api/deliveries", (PrintStore store) => store.Recent());

app.MapGet("/api/prior-studies", async (string patient, SiimClient siim, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(patient))
    {
        return Results.BadRequest(new { error = "Name the patient id." });
    }

    return Results.Ok(await siim.GetStudiesAsync(patient, cancellationToken));
});

if (servesWeb)
{
    // Angular routes such as /desk and /office load index.html. Unknown /api paths stay 404.
    app.MapFallback(async context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(Path.Combine(webRoot, "index.html"));
    });
}

app.Run();

static string FindRoot(string start)
{
    var dir = new DirectoryInfo(start);
    while (dir is not null)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "rules")))
        {
            return dir.FullName;
        }

        dir = dir.Parent;
    }

    return start;
}

// Reads KEY=VALUE lines from the first .env file that exists and can be read. Blank lines and # comments
// are skipped, a leading "export " is allowed, and matching quotes around a value are removed.
static void LoadDotEnv(ConfigurationManager configuration, string[] candidates)
{
    foreach (var path in candidates)
    {
        string[] lines;
        try
        {
            if (!File.Exists(path))
            {
                continue;
            }

            lines = File.ReadAllLines(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            continue;
        }

        var values = new Dictionary<string, string?>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line["export ".Length..].TrimStart();
            }

            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
            {
                value = value[1..^1];
            }

            if (string.IsNullOrEmpty(configuration[key]))
            {
                values[key] = value;
            }
        }

        configuration.AddInMemoryCollection(values);
        return;
    }
}

static string FirstExisting(string? configured, string fallback) =>
    string.IsNullOrWhiteSpace(configured) ? fallback : configured;

// 422 keeps its old meaning (no text could be read), so the print agent still moves those files to rejected.
// 503 means Gemini is unavailable right now. The agent leaves the file in the inbox and tries again later.
static IResult ExtractionFailure(ExtractionResult extraction) => extraction.Status switch
{
    ExtractionStatus.TooLarge => Results.Json(new { error = extraction.Error }, statusCode: StatusCodes.Status413PayloadTooLarge),
    ExtractionStatus.Unsupported => Results.Json(new { error = extraction.Error }, statusCode: StatusCodes.Status415UnsupportedMediaType),
    ExtractionStatus.Unavailable => Results.Json(new { error = extraction.Error }, statusCode: StatusCodes.Status503ServiceUnavailable),
    _ => Results.UnprocessableEntity(new { error = extraction.Error }),
};

public sealed class EvaluationRequest
{
    public string Text { get; set; } = "";
    public string? Source { get; set; }
    public string? OfficeName { get; set; }
    public string? PatientId { get; set; }

    // "gemini" or "tesseract" when the desk got this text from a scan. Adds transcript notes to the decisions.
    public string? TextOrigin { get; set; }

    // Why the backup reader was used, as returned by /api/extract.
    public string? TextNote { get; set; }
}

public sealed class SampleFax
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string File { get; set; } = "";
    public bool Demo { get; set; }
    public string? Reply { get; set; }
}

public static class SamplePdfs
{
    public static readonly string[] TextLayer = ["rowe-lumbar", "rowe-lumbar-reply", "knee-0847", "knee-0847-reply"];
    public const string NoTextLayer = "scanned-no-text";
}

public partial class Program;
