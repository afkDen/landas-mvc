using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Reports;

/// <summary>Conditions on reports that more than one query needs.</summary>
public static class ReportQueries
{
    /// <summary>On the map now. The same rule as <see cref="ReportRules.IsLive"/>, in a form the database can run.</summary>
    public static IQueryable<Report> WhereLive(this IQueryable<Report> reports, DateTimeOffset now) => reports.Where(r =>
        r.MergedIntoId == null && r.ClosedAt == null
        && ((r.Tier == ProblemTier.Permanent && (r.Status == ReportStatus.Pending || r.Status == ReportStatus.Verified))
            || (r.Tier == ProblemTier.Temporary && r.ExpiresAt > now
                && (r.Status == ReportStatus.Open || r.Status == ReportStatus.Unconfirmed || r.Status == ReportStatus.Verified))));

    /// <summary>
    /// Whether anyone but the reporter looked at it. A trusted person's report goes on the map as open at once, and
    /// lists should not call that "Checked".
    /// </summary>
    public static IQueryable<Report> WhereChecked(this IQueryable<Report> reports, bool isChecked) => reports.Where(r =>
        (r.VerifiedAt != null || r.Status == ReportStatus.Verified
            || (r.Status == ReportStatus.Open && r.Votes.Any(v => v.Kind == VoteKind.StillThere))) == isChecked);

    /// <summary>Live, or held for a moderator: the reports a moderator can still act on.</summary>
    public static IQueryable<Report> WhereUndecided(this IQueryable<Report> reports, DateTimeOffset now) => reports.Where(r =>
        r.MergedIntoId == null && r.ClosedAt == null
        && r.Status != ReportStatus.Cleared && r.Status != ReportStatus.Rejected && r.Status != ReportStatus.Merged
        && (r.Tier == ProblemTier.Permanent || r.ExpiresAt > now));
}
