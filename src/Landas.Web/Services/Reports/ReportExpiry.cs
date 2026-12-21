using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

/// <summary>Closes temporary reports whose time is over.</summary>
public interface IReportExpiry
{
    /// <summary>Returns how many reports were closed.</summary>
    Task<int> CloseExpiredAsync(CancellationToken cancellationToken = default);
}

/// <remarks>
/// Lists already leave out a report the moment it expires. Closing it also tells the reporter and removes a photo
/// nobody checked. The status stays as it was, because "Cleared" means people said the problem is gone.
/// </remarks>
public class ReportExpiry(ApplicationDbContext db, TimeProvider time) : IReportExpiry
{
    public async Task<int> CloseExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Reports.Where(r => r.MergedInto != null && r.ReporterId != null
                && r.MergedInto.Tier == ProblemTier.Temporary && r.MergedInto.ClosedAt == null && r.MergedInto.ExpiresAt <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.HasUnseenUpdate, true), cancellationToken);
        var closed = await db.Reports.Where(r => r.MergedIntoId == null
                && r.Tier == ProblemTier.Temporary && r.ClosedAt == null && r.ExpiresAt <= now)
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.ClosedAt, r => r.ExpiresAt)
                .SetProperty(r => r.HasUnseenUpdate, r => r.ReporterId != null), cancellationToken);
        await db.ReportPhotos.Where(p => p.Status == PhotoStatus.Pending && p.Report!.ClosedAt != null)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return closed;
    }
}

/// <summary>Runs <see cref="IReportExpiry"/> every few minutes while the app is up.</summary>
public class ReportExpiryJob(IServiceScopeFactory scopes, TimeProvider time, ILogger<ReportExpiryJob> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IReportExpiry>().CloseExpiredAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // The database may be away for a moment. The next round tries again.
                logger.LogError(error, "Expired reports could not be closed.");
            }
        }
    }
}
