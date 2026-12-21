namespace Landas.Web.Services.Hatid;

/// <summary>Deletes shared walks that ran out of time, once a minute while the app runs.</summary>
public class HatidSweep(IServiceScopeFactory scopes, TimeProvider time, ILogger<HatidSweep> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SweepAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IHatidService>().RemoveExpiredAsync(cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The database may be away for a moment. The next minute tries again.
            logger.LogError(error, "Expired shared walks could not be removed.");
        }
    }
}
