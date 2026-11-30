namespace PaPack.Agent;

public sealed class Worker(ILogger<Worker> logger, IConfiguration configuration) : BackgroundService
{
    private readonly HttpClient _http = new();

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
                        MoveTo(path, sent);
                        logger.LogInformation("Shipped {File} to the imaging center.", name);
                    }
                    else if (status == 422)
                    {
                        MoveTo(path, rejected);
                        logger.LogWarning("Moved {File} aside. The PDF has no text layer.", name);
                    }
                    else
                    {
                        logger.LogWarning("Left {File} in the inbox after status {Status}.", name, status);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(exception, "Could not ship {File}. It stays in the inbox.", name);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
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
