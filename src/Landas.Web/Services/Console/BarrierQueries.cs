using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>The rules of <see cref="RepairRules.StageOf"/> in a form the database can run.</summary>
public static class BarrierQueries
{
    public static IQueryable<Report> WhereBarrier(this IQueryable<Report> reports, DateTimeOffset now)
    {
        var fixedSince = now.AddDays(-RepairRules.FixedShownDays);
        return reports.Where(r => r.Tier == ProblemTier.Permanent && r.MergedIntoId == null
            && (r.Status == ReportStatus.Verified
                || (r.Status == ReportStatus.Pending && r.Repair!.Status == RepairStatus.Done)
                || (r.Status == ReportStatus.Cleared && r.Repair != null && r.ClosedAt >= fixedSince)));
    }

    public static IQueryable<Report> WhereGroup(this IQueryable<Report> barriers, BarrierGroup? group) => group switch
    {
        BarrierGroup.NeedsPlan => barriers.Where(r => r.Status == ReportStatus.Verified && r.Repair == null),
        BarrierGroup.Planned => barriers.Where(r => r.Status == ReportStatus.Verified && r.Repair != null),
        BarrierGroup.Checking => barriers.Where(r => r.Status == ReportStatus.Pending),
        BarrierGroup.Fixed => barriers.Where(r => r.Status == ReportStatus.Cleared),
        _ => barriers
    };

    /// <summary>What needs the officer first, then the newest.</summary>
    public static IQueryable<Report> OrderByNeed(this IQueryable<Report> barriers) => barriers
        .OrderBy(r => r.Status == ReportStatus.Verified ? (r.Repair == null ? 0 : 1) : r.Status == ReportStatus.Pending ? 2 : 3)
        .ThenByDescending(r => r.VerifiedAt)
        .ThenBy(r => r.Id);

    public static BarrierGroup GroupOf(BarrierStage stage) => stage switch
    {
        BarrierStage.NeedsPlan => BarrierGroup.NeedsPlan,
        BarrierStage.Planned or BarrierStage.StillThere => BarrierGroup.Planned,
        BarrierStage.Checking => BarrierGroup.Checking,
        _ => BarrierGroup.Fixed
    };
}
