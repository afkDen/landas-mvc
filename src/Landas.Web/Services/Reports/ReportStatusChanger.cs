using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Console;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

/// <summary>
/// Writes a new state onto a report, with everything that goes with it: dates, the reporter's trust, the "Updated"
/// mark in My reports and the end of its repair. The caller saves. The report must be loaded with its reporter and its
/// repair.
/// </summary>
public class ReportStatusChanger(ApplicationDbContext db, IRepairOutcome repairOutcome, TimeProvider time)
{
    /// <summary>Other people can raise someone's trust at most this many times in a day.</summary>
    private const int TrustGainsPerDay = 5;

    public async Task ApplyAsync(Report report, NextState next, bool byModerator, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var before = report.Status;
        var verifiedBefore = report.VerifiedAt is not null;

        report.Status = next.Status;
        report.ExpiresAt = next.ExpiresAt;
        report.ClosedAt = next.Closed ? now : report.ClosedAt;
        report.VerifiedAt = next.Verified ? now : report.VerifiedAt;

        // Always write the row, so its version catches two people answering at the same moment.
        db.Entry(report).Property(r => r.Status).IsModified = true;
        if (next.Status == before)
        {
            return;
        }

        report.UpdatedAt = now;
        await MarkChangedAsync(report, cancellationToken);
        if (next.Status == ReportStatus.Cleared && report.Repair is { } repair)
        {
            repairOutcome.WalkersSayFixed(repair);
        }

        // Confirming a problem again after a repair does not pay the reporter twice.
        var paidBefore = next.Status == ReportStatus.Verified && verifiedBefore;
        if (report.Reporter is not null && !paidBefore)
        {
            var change = ReportRules.TrustChange(before, next.Status, byModerator);
            if (change < 0 || byModerator || await MayGainTrustAsync(report, now, cancellationToken))
            {
                report.Reporter.Trust += change;
            }
        }
    }

    /// <summary>Shows "Updated" to the reporter and to everyone whose own pin joined this report.</summary>
    public async Task MarkChangedAsync(Report report, CancellationToken cancellationToken)
    {
        var joined = await db.Reports.Where(r => r.MergedIntoId == report.Id).ToListAsync(cancellationToken);
        foreach (var changed in joined.Append(report))
        {
            changed.HasUnseenUpdate = changed.ReporterId is not null;
        }
    }

    private async Task<bool> MayGainTrustAsync(Report report, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dayAgo = now.AddDays(-1);
        var confirmedToday = await db.Reports.CountAsync(
            r => r.ReporterId == report.ReporterId && r.Id != report.Id
                && (r.VerifiedAt >= dayAgo
                    || (r.Status == ReportStatus.Open && !r.TrustedOrigin && r.UpdatedAt >= dayAgo)),
            cancellationToken);
        return confirmedToday < TrustGainsPerDay;
    }
}
