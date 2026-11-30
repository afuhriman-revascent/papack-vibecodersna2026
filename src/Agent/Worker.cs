namespace PaPack.Agent;

public sealed class Worker(ILogger<Worker> logger, IConfiguration configuration) : BackgroundService
{
    private readonly HttpClient _http = new();
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var watch = configuration["WATCH_PATH"] ?? Path.Combine(Directory.GetCurrentDirectory(), "data", "inbox");
        var intake = configuration["INTAKE_URL"] ?? "http://localhost:8080/api/intake";
        var token = configuration["INTAKE_TOKEN"] ?? "";
        var office = configuration["OFFICE_NAME"] ?? "Rowe Orthopedics";
        Directory.CreateDirectory(watch);
        logger.LogInformation("Watching {Path} for PDF print jobs.", watch);

        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var path in Directory.EnumerateFiles(watch, "*.pdf"))
            {
                var name = Path.GetFileName(path);
                if (!_seen.Add(name))
                {
                    continue;
                }

                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(300), stoppingToken);
                    await using var stream = File.OpenRead(path);
                    using var content = new MultipartFormDataContent();
                    content.Add(new StreamContent(stream), "file", name);
                    content.Add(new StringContent(office), "office");
                    using var request = new HttpRequestMessage(HttpMethod.Post, intake) { Content = content };
                    request.Headers.TryAddWithoutValidation("X-Intake-Token", token);
                    using var response = await _http.SendAsync(request, stoppingToken);
                    logger.LogInformation("Shipped {File} to the imaging center: {Status}", name, (int)response.StatusCode);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _seen.Remove(name);
                    logger.LogWarning(exception, "Could not ship {File}.", name);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
