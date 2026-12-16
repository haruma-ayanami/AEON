using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AEON.Worker;

internal sealed class ScannerWorker(IServiceScopeFactory scopes, ILogger<ScannerWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            int delay;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var scanner = scope.ServiceProvider.GetRequiredService<BlockScanner>();
                delay = await scanner.ScanAsync(stoppingToken) ? 1 : 15;
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                failures = Math.Min(6, failures + 1);
                delay = Math.Min(120, 2 << failures);
                // Provider URLs may contain credentials. Do not write HTTP exception bodies to logs.
                log.LogWarning("EVM sync paused: {Reason}. Retrying in {Delay}s.",
                    ex is InvalidDataException ? ex.Message : ex.GetType().Name, delay);
            }
            await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
        }
    }
}
