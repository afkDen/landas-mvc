using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

public class ReportVoteService(ApplicationDbContext db, ReportStatusChanger changer, TimeProvider time) : IReportVoteService
{
    private const int Tries = 3;

    public async Task<ServiceResult<VoteEligibility>> CastAsync(
        Guid userId, Guid reportId, VoteKind answer, double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await TryCastAsync(userId, reportId, answer, latitude, longitude, cancellationToken);
            }
            catch (DbUpdateException) when (attempt < Tries)
            {
                // Somebody else answered at the same moment. Read the report again and count both.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<ServiceResult<VoteEligibility>> TryCastAsync(
        Guid userId, Guid reportId, VoteKind answer, double latitude, double longitude, CancellationToken cancellationToken)
    {
        var report = await db.Reports
            .Include(r => r.Kind).Include(r => r.Reporter).Include(r => r.Votes).Include(r => r.Repair)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == reportId && r.MergedIntoId == null, cancellationToken);
        var voter = await db.Users.FindAsync([userId], cancellationToken);
        if (report is null || voter is null || report.Status is ReportStatus.Held or ReportStatus.Rejected)
        {
            return ServiceResult<VoteEligibility>.Fail(ServiceError.NotFound, "error_not_found");
        }

        var now = time.GetUtcNow();
        var state = ReportState.Of(report);
        var weight = ReportRules.VoteWeight(voter.Trust, voter.CreatedAt, now);
        var distance = ReportRules.DistanceMeters(report.Location.Y, report.Location.X, latitude, longitude);
        var eligibility = ReportRules.Eligibility(state, report.ReporterId, userId, distance, weight, now);
        if (eligibility != VoteEligibility.Counted)
        {
            return ServiceResult<VoteEligibility>.Ok(eligibility);
        }

        var vote = report.Votes.SingleOrDefault(v => v.UserId == userId);
        if (vote is null)
        {
            vote = new ReportVote { UserId = userId };
            report.Votes.Add(vote);
        }

        (vote.Kind, vote.Weight, vote.CreatedAt) = (answer, weight, now);

        // After a city office says the repair is done, only answers given since then count.
        var countFrom = report.Repair?.UpdatedAt ?? DateTimeOffset.MinValue;
        var votes = report.Votes.Where(v => v.CreatedAt >= countFrom)
            .Select(v => new CountedVote(v.Kind, v.Weight, v.CreatedAt)).ToList();
        var next = ReportRules.Next(state, votes, new CountedVote(answer, weight, now), now);
        await changer.ApplyAsync(report, next, byModerator: false, cancellationToken);
        if (next.Status == ReportStatus.Cleared && report.Repair is { Status: RepairStatus.Scheduled } repair)
        {
            repair.Status = RepairStatus.Resolved;
            repair.UpdatedAt = now;
            db.RepairUpdates.Add(new RepairUpdate { RepairId = repair.Id, Status = RepairStatus.Resolved, CreatedAt = now });
        }

        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<VoteEligibility>.Ok(VoteEligibility.Counted);
    }
}
