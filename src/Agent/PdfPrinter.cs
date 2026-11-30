using System.Diagnostics;

namespace PaPack.Agent;

public sealed class PdfPrinter(ILogger<PdfPrinter> logger, IConfiguration configuration) : IHostedService
{
    private Process? _process;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.Equals(configuration["START_PRINTER"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        if (!OperatingSystem.IsMacOS() || !File.Exists("/usr/bin/ippeveprinter"))
        {
            logger.LogInformation("PDF printer stays off. It runs on macOS when START_PRINTER is not false.");
            return Task.CompletedTask;
        }

        var watch = AgentPaths.Watch(configuration);
        Directory.CreateDirectory(watch);
        var port = string.IsNullOrWhiteSpace(configuration["PRINTER_PORT"]) ? "8631" : configuration["PRINTER_PORT"]!;
        var start = new ProcessStartInfo
        {
            FileName = "/usr/bin/ippeveprinter",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-f");
        start.ArgumentList.Add("application/pdf");
        start.ArgumentList.Add("-F");
        start.ArgumentList.Add("application/pdf");
        // -d is the spool directory ippeveprinter keeps. -D is a device URI and does not land the PDF here.
        start.ArgumentList.Add("-d");
        start.ArgumentList.Add(watch);
        start.ArgumentList.Add("-k");
        start.ArgumentList.Add("-p");
        start.ArgumentList.Add(port);
        start.ArgumentList.Add("-r");
        start.ArgumentList.Add("off");
        start.ArgumentList.Add("PA Pack");

        _process = new Process { StartInfo = start, EnableRaisingEvents = true };
        _process.OutputDataReceived += (_, eventArgs) => Log(eventArgs.Data);
        _process.ErrorDataReceived += (_, eventArgs) => Log(eventArgs.Data);
        if (!_process.Start())
        {
            logger.LogWarning("Could not start ippeveprinter.");
            return Task.CompletedTask;
        }

        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        logger.LogInformation("PDF printer is listening on 127.0.0.1:{Port} and writing to {Path}.", port, watch);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_process is not { HasExited: false })
        {
            return Task.CompletedTask;
        }

        _process.Kill(entireProcessTree: true);
        _process.WaitForExit(TimeSpan.FromSeconds(2));
        return Task.CompletedTask;
    }

    private void Log(string? line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            logger.LogInformation("Printer: {Line}", line);
        }
    }
}
