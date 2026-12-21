using System.Threading.RateLimiting;

namespace Landas.Web.Services.Reports;

/// <summary>
/// How many photos one account may send in a day, with a new report or as a change of one. Kept in memory, so it starts
/// again when the app does. It protects the server from work, not the data.
/// </summary>
public sealed class PhotoLimit : IDisposable
{
    public const int PhotosPerDay = 30;

    private readonly PartitionedRateLimiter<Guid> _sent = PartitionedRateLimiter.Create<Guid, Guid>(userId =>
        RateLimitPartition.GetFixedWindowLimiter(userId, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = PhotosPerDay, Window = TimeSpan.FromDays(1)
        }));

    /// <summary>Counts one photo. False when the day's photos are used up.</summary>
    public bool TryTake(Guid userId)
    {
        using var lease = _sent.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose() => _sent.Dispose();
}
