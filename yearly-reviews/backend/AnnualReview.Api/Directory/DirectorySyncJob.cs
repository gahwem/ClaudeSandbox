namespace AnnualReview.Api.Directory;

/// <summary>Re-reads Active Directory periodically (Directory:SyncIntervalHours, default 6) so arrivals, departures and manager changes are picked up.</summary>
public sealed class DirectorySyncJob(IServiceScopeFactory scopes, IConfiguration config, ILogger<DirectorySyncJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(Math.Max(1, config.GetValue("Directory:SyncIntervalHours", 6)));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<DirectorySync>().RunAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Scheduled directory sync failed");
            }
        }
    }
}
