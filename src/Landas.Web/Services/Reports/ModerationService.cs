using System.Security.Cryptography;
using System.Text;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

public class ModerationService(
    ApplicationDbContext db,
    IAreaAccess areaAccess,
    IActivityLog activity,
    ReportStatusChanger changer,
    TimeProvider time) : IModerationService
{
    private const int PageSize = 10;
    private const int PairsShown = 30;

    /// <summary>Stands in for an erased picture. The row stays, so the reporter can read what happened to the photo.</summary>
    private static readonly byte[] NoPicture = [0];

    public async Task<WaitingReportsPage> GetReportsAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var waiting = InScope(db.Reports.AsNoTracking(), await GetScopeAsync(moderatorId, cancellationToken))
            .WhereUndecided(now)
            .Where(r => r.Status == ReportStatus.Held || r.Status == ReportStatus.Pending)
            // Only walkers on the spot can say if a repair worked.
            .Where(r => r.Repair == null || r.Repair.Status != RepairStatus.Done);
        var pager = PagerPage.For(page, await waiting.CountAsync(cancellationToken), PageSize);
        var rows = await waiting
            .OrderByDescending(r => r.Status == ReportStatus.Held).ThenBy(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip((pager.Page - 1) * PageSize).Take(PageSize)
            .Select(r => new
            {
                r.Id, r.Kind, r.Status, AreaName = r.Area!.Name, r.Location, r.Note, r.IsDemo, r.ReporterId, r.Reporter,
                StillThere = r.Votes.Where(v => v.Kind == VoteKind.StillThere).Sum(v => v.Weight),
                Cleared = r.Votes.Where(v => v.Kind == VoteKind.Cleared).Sum(v => v.Weight)
            })
            .ToListAsync(cancellationToken);
        return new WaitingReportsPage(
            [.. rows.Select(r => new WaitingReport(
                r.Id, r.Kind!, r.Status, r.AreaName, r.Location.Y, r.Location.X, r.Note, r.StillThere, r.Cleared,
                MakeAlias(r.Id, r.Reporter, now), r.IsDemo))],
            pager);
    }

    public async Task<WaitingPhotosPage> GetPhotosAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var reports = InScope(db.Reports.AsNoTracking(), await GetScopeAsync(moderatorId, cancellationToken));
        var photos = db.ReportPhotos.AsNoTracking().Where(p => reports.Any(r => r.Id == p.ReportId));

        var waiting = photos.Where(p => p.Status == PhotoStatus.Pending && p.Report!.ClosedAt == null);
        var pager = PagerPage.For(page, await waiting.CountAsync(cancellationToken), PageSize);
        var rows = await waiting.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .Skip((pager.Page - 1) * PageSize).Take(PageSize)
            .Select(p => new { p.Id, p.ReportId, p.Report!.Kind, p.Width, p.Height, p.UploadedBy, p.Report.IsDemo })
            .ToListAsync(cancellationToken);
        var flagged = await photos.Where(p => p.Status == PhotoStatus.Approved && p.Flags.Count > 0)
            .OrderByDescending(p => p.HiddenAt != null).ThenByDescending(p => p.Flags.Count).ThenBy(p => p.Id)
            .Take(PageSize)
            .Select(p => new
            {
                p.Id, p.Report!.Kind, p.Width, p.Height, IsHidden = p.HiddenAt != null, Reasons = p.Flags.Select(f => f.Reason).ToList()
            })
            .ToListAsync(cancellationToken);
        return new WaitingPhotosPage(
            [.. flagged.Select(p => new FlaggedPhoto(
                p.Id, p.Kind!, p.Width, p.Height, p.IsHidden, p.Reasons.Count, [.. p.Reasons.Distinct().Order()]))],
            [.. rows.Select(p => new WaitingPhoto(p.Id, p.Kind!, p.Width, p.Height, MakeAlias(p.ReportId, p.UploadedBy, now), p.IsDemo))],
            pager);
    }

    public async Task<IReadOnlyList<ReportPair>> GetPairsAsync(Guid moderatorId, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var scope = await GetScopeAsync(moderatorId, cancellationToken);
        var reports = InScope(db.Reports.AsNoTracking(), scope).WhereUndecided(now);
        var pairs = await reports
            .SelectMany(a => reports.Where(b => b.KindCode == a.KindCode && b.Id.CompareTo(a.Id) > 0
                && a.Location.Distance(b.Location) <= ReportRules.DuplicateMeters), (a, b) => new { a, b })
            .OrderBy(p => p.a.Location.Distance(p.b.Location))
            .Take(PairsShown)
            .Select(p => new { AId = p.a.Id, BId = p.b.Id, Meters = p.a.Location.Distance(p.b.Location) })
            .ToListAsync(cancellationToken);

        var ids = pairs.SelectMany(p => new[] { p.AId, p.BId }).Distinct().ToList();
        var sides = await db.Reports.AsNoTracking().Where(r => ids.Contains(r.Id))
            .Select(r => new
            {
                r.Id, r.Kind, r.Status, r.Reporter,
                StillThere = r.Votes.Where(v => v.Kind == VoteKind.StillThere).Sum(v => v.Weight),
                HasPhoto = r.Photo != null && r.Photo.Status != PhotoStatus.Rejected
            })
            .ToDictionaryAsync(r => r.Id, cancellationToken);
        return [.. pairs.Select(p => new ReportPair(sides[p.AId].Kind!, (int)Math.Round(p.Meters), Side(p.AId), Side(p.BId)))];

        PairSide Side(Guid id) =>
            new(id, sides[id].Status, sides[id].StillThere, sides[id].HasPhoto, MakeAlias(id, sides[id].Reporter, now));
    }

    public Task<ServiceResult> ApproveReportAsync(Guid moderatorId, Guid reportId, CancellationToken cancellationToken = default) =>
        DecideReportAsync(moderatorId, reportId, approve: true, cancellationToken);

    public Task<ServiceResult> RejectReportAsync(Guid moderatorId, Guid reportId, CancellationToken cancellationToken = default) =>
        DecideReportAsync(moderatorId, reportId, approve: false, cancellationToken);

    private async Task<ServiceResult> DecideReportAsync(Guid moderatorId, Guid reportId, bool approve, CancellationToken cancellationToken)
    {
        var report = await FindReportAsync(moderatorId, reportId, cancellationToken);
        if (report is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "error_not_found");
        }

        if (report.ReporterId == moderatorId)
        {
            return ServiceResult.Fail(ServiceError.Forbidden, "console_mod_error_own");
        }

        if (!IsUndecided(report) || (approve && !MayApprove(report)))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "console_mod_error_done");
        }

        var next = !approve
            ? new NextState(ReportStatus.Rejected, report.ExpiresAt, Closed: true)
            : new NextState(
                report.Tier == ProblemTier.Permanent ? ReportStatus.Verified : ReportStatus.Open, report.ExpiresAt, Verified: true);
        await changer.ApplyAsync(report, next, byModerator: true, cancellationToken);
        if (!approve)
        {
            // Words from a refused report are not kept, and neither is its photo.
            report.Note = null;
            await db.ReportPhotos.Where(p => p.ReportId == reportId && p.Status != PhotoStatus.Rejected)
                .ForEachAsync(Erase, cancellationToken);
        }

        await LogAsync(moderatorId, approve ? "report.approve" : "report.reject", $"report:{reportId}", null, cancellationToken);
        return await SaveAsync(!approve
            ? "console_mod_done_rejected"
            : report.Tier == ProblemTier.Permanent ? "console_mod_done_confirmed" : "console_mod_done_shown", cancellationToken);
    }

    public Task<ServiceResult> ApprovePhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default) =>
        DecidePhotoAsync(moderatorId, photoId, "photo.approve", "console_mod_done_photo_shown", photo =>
        {
            if (photo.Status != PhotoStatus.Pending)
            {
                return false;
            }

            photo.Status = PhotoStatus.Approved;
            return true;
        }, cancellationToken);

    public Task<ServiceResult> RejectPhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default) =>
        DecidePhotoAsync(moderatorId, photoId, "photo.reject", "console_mod_done_photo_deleted", photo =>
        {
            var isWaiting = photo.Status == PhotoStatus.Pending || (photo.Status == PhotoStatus.Approved && photo.Flags.Count > 0);
            if (isWaiting)
            {
                Erase(photo);
            }

            return isWaiting;
        }, cancellationToken);

    public Task<ServiceResult> KeepPhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default) =>
        DecidePhotoAsync(moderatorId, photoId, "photo.keep", "console_mod_done_photo_kept", photo =>
        {
            if (photo.Status != PhotoStatus.Approved || photo.Flags.Count == 0)
            {
                return false;
            }

            photo.HiddenAt = null;
            photo.Flags.Clear();
            return true;
        }, cancellationToken);

    /// <param name="decide">Changes the photo, or returns false when somebody already decided.</param>
    private async Task<ServiceResult> DecidePhotoAsync(
        Guid moderatorId, Guid photoId, string action, string successKey, Func<ReportPhoto, bool> decide, CancellationToken cancellationToken)
    {
        var photo = await db.ReportPhotos.Include(p => p.Report).Include(p => p.Flags)
            .SingleOrDefaultAsync(p => p.Id == photoId, cancellationToken);
        var scope = await GetScopeAsync(moderatorId, cancellationToken);
        if (photo is null || !scope.Covers(photo.Report!.AreaCode))
        {
            return ServiceResult.Fail(ServiceError.NotFound, "error_not_found");
        }

        if (photo.Report.ReporterId == moderatorId || photo.UploadedById == moderatorId)
        {
            return ServiceResult.Fail(ServiceError.Forbidden, "console_mod_error_own");
        }

        if (!decide(photo))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "console_mod_error_done");
        }

        await changer.MarkChangedAsync(photo.Report, cancellationToken);
        await LogAsync(moderatorId, action, $"photo:{photoId}", null, cancellationToken);
        return await SaveAsync(successKey, cancellationToken);
    }

    private static void Erase(ReportPhoto photo)
    {
        (photo.Status, photo.Content, photo.Width, photo.Height) = (PhotoStatus.Rejected, NoPicture, 0, 0);
        photo.Flags.Clear();
    }

    public async Task<ServiceResult> MergeAsync(
        Guid moderatorId, Guid duplicateId, Guid keepId, CancellationToken cancellationToken = default)
    {
        var duplicate = await FindReportAsync(moderatorId, duplicateId, cancellationToken);
        var keep = await FindReportAsync(moderatorId, keepId, cancellationToken);
        if (duplicate is null || keep is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "error_not_found");
        }

        if (duplicate.ReporterId == moderatorId || keep.ReporterId == moderatorId)
        {
            return ServiceResult.Fail(ServiceError.Forbidden, "console_mod_error_own");
        }

        if (!IsUndecided(duplicate) || !IsUndecided(keep))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "console_mod_error_done");
        }

        var metersApart = ReportRules.DistanceMeters(
            keep.Location.Y, keep.Location.X, duplicate.Location.Y, duplicate.Location.X);
        if (duplicateId == keepId || duplicate.KindCode != keep.KindCode || metersApart > ReportRules.DuplicateMeters)
        {
            return ServiceResult.Fail(ServiceError.Invalid, "console_mod_error_pair");
        }

        if (duplicate.Repair is not null)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "console_mod_error_repair");
        }

        var now = time.GetUtcNow();
        var latest = MoveVotes(duplicate, keep, metersApart, now);
        if (latest is not null)
        {
            var next = ReportRules.Next(ReportState.Of(keep), ReportRules.CountedVotes(keep), latest, now);
            await changer.ApplyAsync(keep, next, byModerator: false, cancellationToken);
        }

        await changer.MarkChangedAsync(keep, cancellationToken);
        await MovePhotoAsync(duplicate, keep, cancellationToken);
        foreach (var joined in await db.Reports.Where(r => r.MergedIntoId == duplicateId).ToListAsync(cancellationToken))
        {
            joined.MergedIntoId = keepId;
        }

        (duplicate.Status, duplicate.MergedIntoId, duplicate.Note, duplicate.UpdatedAt) = (ReportStatus.Merged, keepId, null, now);
        duplicate.HasUnseenUpdate = duplicate.ReporterId is not null;
        await LogAsync(moderatorId, "report.merge", $"report:{duplicateId}", new { into = keepId }, cancellationToken);
        return await SaveAsync("console_mod_done_merged", cancellationToken);
    }

    /// <summary>
    /// Moves answers to the report that stays, one per person, and counts the duplicate's reporter as one more "still
    /// there". Returns the newest of them, or null when nothing moved.
    /// </summary>
    private CountedVote? MoveVotes(Report duplicate, Report keep, double metersApart, DateTimeOffset now)
    {
        var alreadyAnswered = keep.Votes.Select(v => v.UserId).ToHashSet();
        var moving = duplicate.Votes
            .Where(v => v.UserId is not null && v.UserId != keep.ReporterId && !alreadyAnswered.Contains(v.UserId))
            .OrderBy(v => v.CreatedAt).ToList();
        CountedVote? latest = null;
        foreach (var vote in moving)
        {
            keep.Votes.Add(new ReportVote { UserId = vote.UserId, Kind = vote.Kind, Weight = vote.Weight, CreatedAt = vote.CreatedAt });
            latest = new CountedVote(vote.Kind, vote.Weight, vote.CreatedAt);
        }

        db.ReportVotes.RemoveRange(duplicate.Votes);
        if (duplicate.Reporter is not { } reporter || keep.Votes.Any(v => v.UserId == reporter.Id))
        {
            return latest;
        }

        var weight = ReportRules.VoteWeight(reporter.Trust, reporter.CreatedAt, now);
        var eligibility = ReportRules.Eligibility(ReportState.Of(keep), keep.ReporterId, reporter.Id, metersApart, weight, now);
        if (eligibility != VoteEligibility.Counted)
        {
            return latest;
        }

        keep.Votes.Add(new ReportVote { UserId = reporter.Id, Kind = VoteKind.StillThere, Weight = weight, CreatedAt = now });
        return new CountedVote(VoteKind.StillThere, weight, now);
    }

    /// <summary>One photo stays: the kept report's own, unless only the duplicate's is approved.</summary>
    private async Task MovePhotoAsync(Report duplicate, Report keep, CancellationToken cancellationToken)
    {
        var photos = await db.ReportPhotos.Where(p => p.ReportId == duplicate.Id || p.ReportId == keep.Id).ToListAsync(cancellationToken);
        var own = photos.SingleOrDefault(p => p.ReportId == keep.Id);
        var other = photos.SingleOrDefault(p => p.ReportId == duplicate.Id);
        if (other is null)
        {
            return;
        }

        var takeOther = other.Status != PhotoStatus.Rejected
            && (own is null || own.Status == PhotoStatus.Rejected
                || (own.Status == PhotoStatus.Pending && other.Status == PhotoStatus.Approved));
        if (!takeOther)
        {
            db.ReportPhotos.Remove(other);
            return;
        }

        if (own is not null)
        {
            db.ReportPhotos.Remove(own);
        }

        other.ReportId = keep.Id;
    }

    private Task<AreaScope> GetScopeAsync(Guid moderatorId, CancellationToken cancellationToken) =>
        areaAccess.GetScopeAsync(moderatorId, StaffRole.Moderator, cancellationToken);

    private static IQueryable<Report> InScope(IQueryable<Report> reports, AreaScope scope) =>
        reports.Where(r => scope.Everywhere || scope.Codes.Contains(r.AreaCode!));

    /// <summary>The report, or null outside the moderator's areas. Nobody learns that such a report exists.</summary>
    private async Task<Report?> FindReportAsync(Guid moderatorId, Guid reportId, CancellationToken cancellationToken)
    {
        var report = await db.Reports
            .Include(r => r.Kind).Include(r => r.Reporter).Include(r => r.Votes).Include(r => r.Repair)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == reportId, cancellationToken);
        var scope = await GetScopeAsync(moderatorId, cancellationToken);
        return report is not null && scope.Covers(report.AreaCode) ? report : null;
    }

    /// <summary>A report whose repair walkers are checking is theirs to answer.</summary>
    private static bool MayApprove(Report report) =>
        report.Status is ReportStatus.Held or ReportStatus.Pending && report.Repair?.Status != RepairStatus.Done;

    private bool IsUndecided(Report report) =>
        report.ClosedAt is null
        && report.Status is not (ReportStatus.Cleared or ReportStatus.Rejected or ReportStatus.Merged)
        && (report.Tier == ProblemTier.Permanent || report.ExpiresAt > time.GetUtcNow());

    /// <summary>Records the decision with the role that allowed it.</summary>
    private async Task LogAsync(Guid moderatorId, string action, string target, object? details, CancellationToken cancellationToken)
    {
        var isModerator = await db.RoleGrants.AnyAsync(g => g.UserId == moderatorId && g.Role == StaffRole.Moderator, cancellationToken);
        activity.Add(moderatorId, isModerator ? StaffRole.Moderator : StaffRole.Admin, action, target, details);
    }

    private async Task<ServiceResult> SaveAsync(string successKey, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(successKey);
        }
        catch (DbUpdateException)
        {
            // Another moderator decided, or a walker answered, at the same moment.
            return ServiceResult.Fail(ServiceError.Conflict, "report_error_changed");
        }
    }

    private static ReporterAlias MakeAlias(Guid reportId, ApplicationUser? reporter, DateTimeOffset now)
    {
        if (reporter is null)
        {
            return new ReporterAlias(null, TrustBand.New);
        }

        var code = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{reportId}:{reporter.Id}")))[..4];
        var band = ReportRules.IsNewAccount(reporter.CreatedAt, now) || reporter.Trust < ReportRules.KnownTrust
            ? TrustBand.New
            : reporter.Trust >= ReportRules.TrustedTrust ? TrustBand.Trusted : TrustBand.Known;
        return new ReporterAlias(code, band);
    }
}
