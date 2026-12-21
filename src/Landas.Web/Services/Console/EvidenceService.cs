using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

public class EvidenceService(
    ApplicationDbContext db,
    IAreaAccess access,
    IBarrierService barriers,
    IBusyAreaService busyAreas,
    IActivityLog activity,
    TimeProvider time) : IEvidenceService
{
    private const string ActionPrefix = "evidence.";
    private const int MaxBarriers = 2000;

    public async Task<ServiceResult<string>> StartAsync(
        Guid officerId, ConsoleArea area, EvidenceFormat format, CancellationToken cancellationToken = default)
    {
        var scope = await access.GetScopeAsync(officerId, StaffRole.Officer, cancellationToken);
        if (!scope.Covers(area.Code))
        {
            return ServiceResult<string>.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        var dayAgo = time.GetUtcNow().AddDays(-1);
        var madeToday = await db.ActivityLogs.CountAsync(
            a => a.ActorId == officerId && a.At > dayAgo && a.Action.StartsWith(ActionPrefix), cancellationToken);
        if (madeToday >= IEvidenceService.PerDay)
        {
            return ServiceResult<string>.Fail(ServiceError.Forbidden, "console_error_too_many_files");
        }

        var fileNumber = Guid.NewGuid().ToString("N")[..8];
        activity.Add(
            officerId, scope.Everywhere ? StaffRole.Admin : StaffRole.Officer,
            ActionPrefix + format.ToString().ToLowerInvariant(), TargetOf(area, fileNumber));
        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<string>.Ok(fileNumber);
    }

    public async Task<Evidence?> ReadAsync(
        Guid officerId, ConsoleArea area, string fileNumber, CancellationToken cancellationToken = default)
    {
        var target = TargetOf(area, fileNumber);
        var started = await db.ActivityLogs.AsNoTracking()
            .Where(a => a.ActorId == officerId && a.Target == target && a.Action.StartsWith(ActionPrefix))
            .Select(a => (DateTimeOffset?)a.At)
            .FirstOrDefaultAsync(cancellationToken);
        if (started is null)
        {
            return null;
        }

        var list = await barriers.ListAsync(area, group: null, kindCode: null, page: 1, MaxBarriers, cancellationToken);
        var busy = await busyAreas.FindAsync(area, kindCode: null, cancellationToken);
        var squares = await busyAreas.NameAsync(busy.Areas, cancellationToken);
        return new Evidence(area, fileNumber, started.Value, busyAreas.Since, list.Items, squares, busy.Hidden);
    }

    private static string TargetOf(ConsoleArea area, string fileNumber) => $"evidence:{area.Code}:{fileNumber}";
}
