using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

public class BarrierService(ApplicationDbContext db, IAreaAccess access, NearestStation stations, TimeProvider time) : IBarrierService
{
    public async Task<IReadOnlyDictionary<BarrierGroup, int>> CountAsync(ConsoleArea area, CancellationToken cancellationToken = default)
    {
        var rows = await BarriersIn(area)
            .GroupBy(r => new { r.Status, HasRepair = r.Repair != null })
            .Select(g => new { g.Key.Status, g.Key.HasRepair, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Sum(ReportStatus status, bool hasRepair) => rows.Where(r => r.Status == status && r.HasRepair == hasRepair).Sum(r => r.Count);
        return new Dictionary<BarrierGroup, int>
        {
            [BarrierGroup.NeedsPlan] = Sum(ReportStatus.Verified, hasRepair: false),
            [BarrierGroup.Planned] = Sum(ReportStatus.Verified, hasRepair: true),
            [BarrierGroup.Checking] = Sum(ReportStatus.Pending, hasRepair: true),
            [BarrierGroup.Fixed] = Sum(ReportStatus.Cleared, hasRepair: true)
        };
    }

    public async Task<BarrierList> ListAsync(
        ConsoleArea area, BarrierGroup? group, string? kindCode, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var barriers = BarriersIn(area).WhereGroup(group).Where(r => string.IsNullOrEmpty(kindCode) || r.KindCode == kindCode);
        var total = await barriers.CountAsync(cancellationToken);
        var rows = await SelectRows(barriers.OrderByNeed().Skip((PagerPage.For(page, total, pageSize).Page - 1) * pageSize).Take(pageSize))
            .ToListAsync(cancellationToken);
        await stations.LoadAsync(cancellationToken);
        return new BarrierList([.. rows.Select(ToBarrier)], total);
    }

    public async Task<BarrierDetails?> FindAsync(Guid userId, Guid reportId, CancellationToken cancellationToken = default)
    {
        var found = db.Reports.AsNoTracking().WhereBarrier(time.GetUtcNow()).Where(r => r.Id == reportId);
        var row = await SelectRows(found).SingleOrDefaultAsync(cancellationToken);
        if (row is null || !await access.CanActAsync(userId, StaffRole.Officer, row.AreaCode, cancellationToken))
        {
            return null;
        }

        var hasPhoto = await db.ReportPhotos.AnyAsync(
            p => p.ReportId == reportId && p.Status == PhotoStatus.Approved && p.HiddenAt == null, cancellationToken);
        var updates = await db.RepairUpdates.AsNoTracking()
            .Where(u => u.RepairId == row.RepairId)
            .OrderBy(u => u.CreatedAt).ThenBy(u => u.Id)
            .Select(u => new { u.Status, Officer = u.Officer!.DisplayName, u.Note, u.CreatedAt })
            .ToListAsync(cancellationToken);
        var steps = updates.Select((u, i) =>
            new RepairStep(u.Status, i > 0 && updates[i - 1].Status == u.Status, u.Officer, u.Note, u.CreatedAt)).ToList();

        // Confirmed again after the work was done: that is the walkers' answer, and it belongs in the history.
        var answeredAt = row.VerifiedAt;
        if (updates.Any(u => u.Status == RepairStatus.Done && u.CreatedAt < answeredAt))
        {
            var after = steps.FindLastIndex(s => s.At <= answeredAt) + 1;
            steps.Insert(after, new RepairStep(null, IsChange: false, Officer: null, Note: null, answeredAt!.Value));
        }

        await stations.LoadAsync(cancellationToken);
        var barrier = ToBarrier(row);
        var wasDone = updates.Any(u => u.Status == RepairStatus.Done);
        return new BarrierDetails(barrier, RepairRules.CanDelete(barrier.Stage, wasDone), hasPhoto, steps);
    }

    private IQueryable<Report> BarriersIn(ConsoleArea area) =>
        db.Reports.AsNoTracking().WhereBarrier(time.GetUtcNow()).Where(r => area.Codes.Contains(r.AreaCode!));

    private static IQueryable<Row> SelectRows(IQueryable<Report> reports) => reports.Select(r => new Row(
        r.Id, r.Kind!, r.Status, r.AreaCode!, r.Area!.Name, r.Location.Y, r.Location.X, r.VerifiedAt,
        (Guid?)r.Repair!.Id, (RepairStatus?)r.Repair.Status, r.Repair.PlannedFor, r.Repair.Note));

    /// <summary>Five decimals is about a meter, which is as exact as a pin on a phone gets.</summary>
    private BarrierItem ToBarrier(Row row) => new(
        row.Id, row.Kind, RepairRules.StageOf(row.Status, row.RepairStatus)!.Value, row.AreaCode, row.AreaName,
        stations.Find(row.Latitude, row.Longitude), Math.Round(row.Latitude, 5), Math.Round(row.Longitude, 5),
        row.VerifiedAt, row.RepairId, row.PlannedFor, row.Note);

    private sealed record Row(
        Guid Id, ProblemKind Kind, ReportStatus Status, string AreaCode, string AreaName, double Latitude, double Longitude,
        DateTimeOffset? VerifiedAt, Guid? RepairId, RepairStatus? RepairStatus, DateOnly? PlannedFor, string? Note);
}
