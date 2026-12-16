using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace AEON.Worker;

// The Windows launcher signals only its own child workers through a unique file.
// Containers use their normal SIGTERM lifetime and leave this option unset.
internal sealed class LocalStopService(IConfiguration config, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var marker = config["Worker:StopFile"];
        if (string.IsNullOrEmpty(marker)) return;
        if (!Path.IsPathFullyQualified(marker))
            throw new InvalidOperationException("Worker__StopFile must be an absolute path.");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            if (File.Exists(marker))
            {
                lifetime.StopApplication();
                return;
            }
            if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
        }
    }
}
