namespace PaPack.Agent;

public sealed class Worker(ILogger<Worker> logger, IConfiguration configuration) : BackgroundService
{
    // Scans are transcribed by Gemini on the desk side, which can take tens of seconds.
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(3) };

    // Files that failed to ship wait before the next try, so an outage does not resend them every pass.
    private readonly Dictionary<string, (int Failures, DateTimeOffset NextTry)> _retry = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var watch = AgentPaths.Watch(configuration);
        var sent = AgentPaths.Beside(watch, "sent");
        var rejected = AgentPaths.Beside(watch, "rejected");
        var intake = configuration["INTAKE_URL"] ?? "http://localhost:8080/api/intake";
        var token = configuration["INTAKE_TOKEN"] ?? "";
        var office = configuration["OFFICE_NAME"] ?? "Rowe Orthopedics";
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(sent);
        Directory.CreateDirectory(rejected);
        logger.LogInformation("Watching {Path} for PDF print jobs.", watch);

        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var path in Directory.EnumerateFiles(watch, "*.pdf"))
            {
                if (_retry.TryGetValue(path, out var waiting) && DateTimeOffset.UtcNow < waiting.NextTry)
                {
                    continue;
                }

                if (!await IsSettledAsync(path, stoppingToken))
                {
                    continue;
                }

                var name = Path.GetFileName(path);
                try
                {
                    var status = await UploadAsync(path, name, intake, token, office, stoppingToken);
                    if (status == 200)
                    {
                        _retry.Remove(path);
                        MoveTo(path, sent);
                        logger.LogInformation("Shipped {File} to the imaging center.", name);
                    }
                    else if (status is 413 or 415 or 422)
                    {
                        // 422: no text could be read. 413: too large. 415: not a PDF or supported image.
                        _retry.Remove(path);
                        MoveTo(path, rejected);
                        logger.LogWarning("Moved {File} aside after status {Status}. The desk could not read it.", name, status);
                    }
                    else
                    {
                        var wait = Backoff(path);
                        logger.LogWarning("Left {File} in the inbox after status {Status}. Next try in {Seconds} seconds.", name, status, (int)wait.TotalSeconds);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    var wait = Backoff(path);
                    logger.LogWarning(exception, "Could not ship {File}. It stays in the inbox. Next try in {Seconds} seconds.", name, (int)wait.TotalSeconds);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private TimeSpan Backoff(string path)
    {
        var failures = _retry.TryGetValue(path, out var previous) ? previous.Failures + 1 : 1;
        var wait = TimeSpan.FromSeconds(Math.Min(5 * Math.Pow(2, failures - 1), 300));
        _retry[path] = (failures, DateTimeOffset.UtcNow + wait);
        return wait;
    }

    private async Task<int> UploadAsync(string path, string name, string intake, string token, string office, CancellationToken stoppingToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var content = new MultipartFormDataContent();
        content.Add(new StreamContent(stream), "file", name);
        content.Add(new StringContent(office), "office");
        using var request = new HttpRequestMessage(HttpMethod.Post, intake) { Content = content };
        request.Headers.TryAddWithoutValidation("X-Intake-Token", token);
        using var response = await _http.SendAsync(request, stoppingToken);
        if (response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity)
        {
            var body = await response.Content.ReadAsStringAsync(stoppingToken);
            logger.LogWarning("Intake rejected {File}: {Body}", name, body);
        }

        return (int)response.StatusCode;
    }

    private static async Task<bool> IsSettledAsync(string path, CancellationToken stoppingToken)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        long first = LengthIfExclusive(path);
        if (first < 0)
        {
            return false;
        }

        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        if (!File.Exists(path))
        {
            return false;
        }

        var second = LengthIfExclusive(path);
        return second > 0 && second == first;
    }

    private static long LengthIfExclusive(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return stream.Length;
        }
        catch (IOException)
        {
            return -1;
        }
        catch (UnauthorizedAccessException)
        {
            return -1;
        }
    }

    private static void MoveTo(string path, string directory)
    {
        Directory.CreateDirectory(directory);
        var name = Path.GetFileName(path);
        var destination = Path.Combine(directory, name);
        if (File.Exists(destination))
        {
            destination = Path.Combine(
                directory,
                $"{Path.GetFileNameWithoutExtension(name)}-{DateTime.UtcNow:yyyyMMddHHmmssfff}{Path.GetExtension(name)}");
        }

        File.Move(path, destination);
    }
}
