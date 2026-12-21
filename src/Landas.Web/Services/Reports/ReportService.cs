using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

public class ReportService(
    ApplicationDbContext db,
    IAreaFinder areas,
    IPhotoCleaner photoCleaner,
    PhotoLimit photoLimit,
    IReportVoteService votes,
    TimeProvider time) : IReportService
{
    private const int PageSize = 20;
    private const int ReportsPerDay = 20;
    private const int ReportsPerDayForNewAccounts = 5;
    private const int ReportsPerTenMinutes = 5;

    /// <summary>This many unchecked reports around one spot in ten minutes makes the next ones wait for a moderator.</summary>
    private const int BusyAreaReports = 10;
    private const double BusyAreaDegrees = 0.005;
    private const double NearMeters = 2000;
    private const double FloodGridDegrees = 0.0004;

    /// <summary>A rounded place may lie just outside the square it belongs to.</summary>
    private const double CellMarginDegrees = 0.005;

    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyList<ProblemKind>> GetKindsAsync(CancellationToken cancellationToken = default) =>
        await db.ProblemKinds.AsNoTracking().Where(k => k.IsActive).OrderBy(k => k.SortOrder).ToListAsync(cancellationToken);

    public async Task<ServiceResult<SentReport>> CreateAsync(Guid userId, ReportForm form, CancellationToken cancellationToken = default)
    {
        var earlier = await FindSentAsync(userId, form.SubmissionKey, cancellationToken);
        if (earlier is not null)
        {
            return ServiceResult<SentReport>.Ok(earlier);
        }

        if (form.Latitude is not { } latitude || form.Longitude is not { } longitude || !MapCell.IsInPhilippines(latitude, longitude))
        {
            return ServiceResult<SentReport>.Invalid(nameof(form.Latitude), "report_spot_error");
        }

        var kind = await db.ProblemKinds.SingleOrDefaultAsync(k => k.Code == form.KindCode && k.IsActive, cancellationToken);
        if (kind is null)
        {
            return ServiceResult<SentReport>.Invalid(nameof(form.KindCode), "share_report_pick_first");
        }

        var now = time.GetUtcNow();
        var reporter = await db.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        var isNew = ReportRules.IsNewAccount(reporter.CreatedAt, now);
        if (await FindLimitAsync(userId, isNew, now, cancellationToken) is { } limit)
        {
            return ServiceResult<SentReport>.Fail(ServiceError.Conflict, limit);
        }

        CleanPhoto? photo = null;
        if (form.Photo is not null)
        {
            var cleaned = await CleanPhotoAsync(userId, form.Photo, cancellationToken);
            if (!cleaned.Succeeded)
            {
                return ServiceResult<SentReport>.Invalid(nameof(form.Photo), cleaned.MessageKey!);
            }

            photo = cleaned.Value;
        }

        var spot = GeoShapes.Point(longitude, latitude);
        var mergeMeters = ReportRules.MergeMeters(kind.Tier);

        // The sender learns whether their report joined another one, so this too looks at the public place only.
        var sameProblem = await db.Reports.WhereLive(now)
            .Where(r => r.KindCode == kind.Code && r.PublicLocation.Distance(spot) <= mergeMeters)
            .OrderBy(r => r.PublicLocation.Distance(spot))
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var trusted = !isNew && reporter.Trust > 0;
        var busy = await IsBusyAreaAsync(latitude, longitude, now, cancellationToken);
        var report = new Report
        {
            // The same key in the database refuses a second copy when two requests arrive together.
            SubmissionKey = form.SubmissionKey == Guid.Empty ? null : form.SubmissionKey,
            ReporterId = userId,
            KindCode = kind.Code,
            Tier = kind.Tier,
            Status = sameProblem is null ? ReportRules.FirstStatus(kind.Tier, trusted, busy) : ReportStatus.Merged,
            MergedIntoId = sameProblem,
            Location = spot,
            AreaCode = await areas.FindCodeAsync(latitude, longitude, cancellationToken),
            StreetKey = form.StreetKey,
            Note = CleanNote(form.Note),
            CreatedAt = now,
            ExpiresAt = now + kind.Lifespan()
        };
        report.TrustedOrigin = report.Status == ReportStatus.Open;
        db.Reports.Add(report);
        if (photo is not null && sameProblem is null)
        {
            db.ReportPhotos.Add(ToEntity(photo, report, userId, now));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await FindSentAsync(userId, form.SubmissionKey, cancellationToken) is { } sent
                ? ServiceResult<SentReport>.Ok(sent)
                : ServiceResult<SentReport>.Fail(ServiceError.Conflict, "report_error_changed");
        }

        if (sameProblem is { } joinedId)
        {
            await votes.CastAsync(userId, joinedId, VoteKind.StillThere, latitude, longitude, cancellationToken);
            await AddPhotoToJoinedAsync(joinedId, photo, userId, now, cancellationToken);
        }

        return ServiceResult<SentReport>.Ok(new SentReport(report.Id, sameProblem ?? report.Id, report.Status == ReportStatus.Held));
    }

    private Task<SentReport?> FindSentAsync(Guid userId, Guid submissionKey, CancellationToken cancellationToken) =>
        db.Reports.Where(r => r.SubmissionKey == submissionKey && r.ReporterId == userId)
            .Select(r => new SentReport(r.Id, r.MergedIntoId ?? r.Id, r.Status == ReportStatus.Held))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The message for someone who has sent too many reports, or null.</summary>
    private async Task<string?> FindLimitAsync(Guid userId, bool isNew, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dayAgo = now.AddDays(-1);
        var sent = await db.Reports.Where(r => r.ReporterId == userId && r.CreatedAt > dayAgo)
            .Select(r => r.CreatedAt).ToListAsync(cancellationToken);
        if (sent.Count >= (isNew ? ReportsPerDayForNewAccounts : ReportsPerDay))
        {
            return "report_error_daily";
        }

        return sent.Count(at => at > now - TenMinutes) >= ReportsPerTenMinutes ? "report_error_busy" : null;
    }

    private async Task<bool> IsBusyAreaAsync(double latitude, double longitude, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var around = GeoShapes.Box(
            longitude - BusyAreaDegrees, latitude - BusyAreaDegrees, longitude + BusyAreaDegrees, latitude + BusyAreaDegrees);
        var since = now - TenMinutes;
        var waiting = await db.Reports.CountAsync(
            r => r.CreatedAt > since && r.VerifiedAt == null
                && (r.Status == ReportStatus.Unconfirmed || r.Status == ReportStatus.Pending || r.Status == ReportStatus.Held)
                && r.Location.Intersects(around),
            cancellationToken);
        return waiting >= BusyAreaReports;
    }

    /// <summary>A report keeps one photo. The first one stays, unless a moderator refused it.</summary>
    private async Task AddPhotoToJoinedAsync(
        Guid reportId, CleanPhoto? photo, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (photo is null)
        {
            return;
        }

        var report = await db.Reports.Include(r => r.Photo).SingleAsync(r => r.Id == reportId, cancellationToken);
        if (report.Photo is null)
        {
            db.ReportPhotos.Add(ToEntity(photo, report, userId, now));
        }
        else if (report.Photo.Status == PhotoStatus.Rejected)
        {
            Replace(report.Photo, photo, userId, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static ReportPhoto ToEntity(CleanPhoto photo, Report report, Guid userId, DateTimeOffset now)
    {
        var entity = new ReportPhoto { Report = report };
        Replace(entity, photo, userId, now);
        return entity;
    }

    private static void Replace(ReportPhoto entity, CleanPhoto photo, Guid userId, DateTimeOffset now)
    {
        (entity.Content, entity.ContentType, entity.Width, entity.Height) = (photo.Content, photo.ContentType, photo.Width, photo.Height);
        (entity.UploadedById, entity.Status, entity.HiddenAt, entity.CreatedAt) = (userId, PhotoStatus.Pending, null, now);
    }

    /// <summary>Opening a picture is heavy work, so every try counts towards the day's limit, also one that fails.</summary>
    private async Task<ServiceResult<CleanPhoto>> CleanPhotoAsync(Guid userId, IFormFile file, CancellationToken cancellationToken) =>
        photoLimit.TryTake(userId)
            ? await photoCleaner.CleanAsync(file, cancellationToken)
            : ServiceResult<CleanPhoto>.Invalid("Photo", "report_photo_error_daily");

    private static string? CleanNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    public async Task<ReportListPage> GetListAsync(ReportFilter filter, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var query = Filter(db.Reports.AsNoTracking(), filter.State, now);
        if (!string.IsNullOrEmpty(filter.Kind))
        {
            query = query.Where(r => r.KindCode == filter.Kind);
        }

        if (!string.IsNullOrEmpty(filter.Area))
        {
            query = query.Where(r => r.AreaCode == filter.Area);
        }

        IOrderedQueryable<Report> ordered;
        if (filter is { Latitude: { } latitude, Longitude: { } longitude } && MapCell.IsInPhilippines(latitude, longitude))
        {
            var spot = ReportRules.ToPublicPoint(GeoShapes.Point(longitude, latitude));
            query = query.Where(r => r.PublicLocation.Distance(spot) <= NearMeters);
            ordered = query.OrderBy(r => r.PublicLocation.Distance(spot)).ThenBy(r => r.Id);
        }
        else
        {
            ordered = query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id);
        }

        var pager = PagerPage.For(filter.Page, await query.CountAsync(cancellationToken), PageSize);
        var rows = await ordered.Skip((pager.Page - 1) * PageSize).Take(PageSize)
            .Select(r => new { r.Id, r.Kind, r.Tier, r.Status, r.ExpiresAt, AreaName = r.Area!.Name, r.IsDemo })
            .ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToList();
        var checkedIds = await db.Reports.Where(r => ids.Contains(r.Id)).WhereChecked(true).Select(r => r.Id).ToListAsync(cancellationToken);
        var usedAreas = await db.Areas.AsNoTracking()
            .Where(a => db.Reports.Any(r => r.AreaCode == a.Code))
            .OrderBy(a => a.Name)
            .Select(a => new Area { Code = a.Code, Name = a.Name })
            .ToListAsync(cancellationToken);
        return new ReportListPage(
            filter,
            [.. rows.Select(r => new ReportRow(r.Id, r.Kind!, StateOf(r.Id, r.Tier, r.Status, r.ExpiresAt), r.AreaName, r.IsDemo))],
            await GetKindsAsync(cancellationToken),
            usedAreas,
            pager);

        PublicReportState StateOf(Guid id, ProblemTier tier, ReportStatus status, DateTimeOffset? expiresAt)
        {
            var state = ReportRules.PublicState(tier, status, expiresAt, now) ?? PublicReportState.Ended;
            return state == PublicReportState.Confirmed && !checkedIds.Contains(id) ? PublicReportState.Reported : state;
        }
    }

    private static IQueryable<Report> Filter(IQueryable<Report> reports, ReportFilterState state, DateTimeOffset now) => state switch
    {
        ReportFilterState.Confirmed => reports.WhereLive(now).WhereChecked(true),
        ReportFilterState.Unchecked => reports.WhereLive(now).WhereChecked(false),
        ReportFilterState.Ended => reports.Where(r => r.MergedIntoId == null
            && r.Status != ReportStatus.Held && r.Status != ReportStatus.Rejected
            && (r.Status == ReportStatus.Cleared || (r.Tier == ProblemTier.Temporary && r.ExpiresAt <= now))),
        _ => reports.WhereLive(now)
    };

    public async Task<ReportDetails?> GetDetailsAsync(Guid id, Guid? viewerId, CancellationToken cancellationToken = default)
    {
        var report = await db.Reports.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new
            {
                r.MergedIntoId, r.Kind, r.Tier, r.Status, r.ExpiresAt, r.ClosedAt, r.Location, r.PublicLocation, r.IsDemo, r.Note, r.CreatedAt, r.ReporterId, r.VerifiedAt,
                IsSeenByOthers = r.Votes.Any(v => v.Kind == VoteKind.StillThere),
                AreaName = r.Area!.Name,
                Photo = r.Photo == null ? null : new { r.Photo.Id, r.Photo.UploadedById, r.Photo.Width, r.Photo.Height, r.Photo.Status, r.Photo.HiddenAt },
                HasJoinedPin = db.Reports.Any(j => j.MergedIntoId == r.Id && j.ReporterId == viewerId && viewerId != null),
                IsTouched = r.Status == ReportStatus.Verified || r.Votes.Any() || r.Repair != null || db.Reports.Any(j => j.MergedIntoId == r.Id),
                YourAnswer = r.Votes.Where(v => v.UserId == viewerId && viewerId != null).Select(v => (VoteKind?)v.Kind).FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (report is null)
        {
            return null;
        }

        if (report.MergedIntoId is { } movedTo)
        {
            return new ReportDetails { Id = id, MovedToId = movedTo };
        }

        var now = time.GetUtcNow();
        var isReporter = viewerId is not null && report.ReporterId == viewerId;
        var state = ReportRules.PublicState(report.Tier, report.Status, report.ExpiresAt, now);
        if (state is null && !isReporter)
        {
            return null;
        }

        var isUndecided = report.ClosedAt is null && (report.Tier == ProblemTier.Permanent || report.ExpiresAt > now)
            && report.Status is ReportStatus.Open or ReportStatus.Unconfirmed or ReportStatus.Pending or ReportStatus.Held;
        var isUploader = viewerId is not null && report.Photo?.UploadedById == viewerId;
        var showsPhoto = report.Photo is { Status: not PhotoStatus.Rejected }
            && (isUploader || (state != PublicReportState.Ended && report.Photo is { Status: PhotoStatus.Approved, HiddenAt: null }));
        return new ReportDetails
        {
            Id = id,
            Kind = report.Kind!,
            Tier = report.Tier,
            Status = report.Status,
            State = state,
            IsSeenByOthers = report.IsSeenByOthers,
            IsVerified = report.VerifiedAt is not null,
            Latitude = isReporter ? report.Location.Y : report.PublicLocation.Y,
            Longitude = isReporter ? report.Location.X : report.PublicLocation.X,
            AreaName = report.AreaName,
            IsDemo = report.IsDemo,
            Photo = showsPhoto ? new ReportPhotoView(report.Photo!.Id, report.Photo.Width, report.Photo.Height, report.Photo.Status) : null,
            IsYours = isReporter || report.HasJoinedPin,
            YourAnswer = report.YourAnswer,
            IsReporter = isReporter,
            CanEdit = isReporter && isUndecided && !report.IsTouched,
            CanDelete = isReporter && !report.IsTouched,
            Note = isReporter ? report.Note : null,
            SentAt = isReporter ? report.CreatedAt : null
        };
    }

    public async Task<MyReportsPage> GetMineAsync(Guid userId, int page, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var mine = db.Reports.AsNoTracking().Where(r => r.ReporterId == userId);
        var pager = PagerPage.For(page, await mine.CountAsync(cancellationToken), PageSize);
        var rows = await mine.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip((pager.Page - 1) * PageSize).Take(PageSize)
            .Select(r => new
            {
                r.Id, r.Kind, r.CreatedAt, r.HasUnseenUpdate, r.IsDemo, r.MergedIntoId,
                Shown = r.MergedInto == null
                    ? new { r.Tier, r.Status, r.ExpiresAt, Photo = r.Photo == null || r.Photo.UploadedById != userId ? null : (PhotoStatus?)r.Photo.Status }
                    : new
                    {
                        r.MergedInto.Tier, r.MergedInto.Status, r.MergedInto.ExpiresAt,
                        Photo = r.MergedInto.Photo == null || r.MergedInto.Photo.UploadedById != userId
                            ? null : (PhotoStatus?)r.MergedInto.Photo.Status
                    }
            })
            .ToListAsync(cancellationToken);

        var updated = rows.Where(r => r.HasUnseenUpdate).Select(r => r.Id).ToList();
        if (updated.Count > 0)
        {
            await db.Reports.Where(r => updated.Contains(r.Id))
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.HasUnseenUpdate, false), cancellationToken);
        }

        return new MyReportsPage(
            [.. rows.Select(r => new MyReportRow(
                r.Id, r.MergedIntoId ?? r.Id, r.Kind!, ToMyState(r.Shown.Tier, r.Shown.Status, r.Shown.ExpiresAt, now),
                r.Shown.Photo, r.CreatedAt, r.HasUnseenUpdate, r.IsDemo))],
            pager);
    }

    private static MyReportState ToMyState(ProblemTier tier, ReportStatus status, DateTimeOffset? expiresAt, DateTimeOffset now) =>
        status switch
        {
            ReportStatus.Rejected => MyReportState.Declined,
            ReportStatus.Held when tier == ProblemTier.Permanent || expiresAt > now => MyReportState.Review,
            _ when !ReportRules.IsLive(tier, status, expiresAt, now) => MyReportState.Ended,
            ReportStatus.Verified => MyReportState.Confirmed,
            _ => tier == ProblemTier.Permanent ? MyReportState.Checking : MyReportState.Live
        };

    public async Task<ServiceResult<ReportForm>> GetForEditAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var found = await FindEditableAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return ServiceResult<ReportForm>.Fail(found.Error, found.MessageKey!);
        }

        var report = found.Value;
        return ServiceResult<ReportForm>.Ok(new ReportForm
        {
            KindCode = report.KindCode,
            Latitude = report.Location.Y,
            Longitude = report.Location.X,
            StreetKey = report.StreetKey,
            Note = report.Note,
            RowVersion = report.RowVersion,
            PhotoId = report.Photo?.Id,
            Kinds = await GetKindsAsync(cancellationToken)
        });
    }

    public async Task<ServiceResult> UpdateAsync(Guid userId, Guid id, ReportForm form, CancellationToken cancellationToken = default)
    {
        var found = await FindEditableAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        if (form.Latitude is not { } latitude || form.Longitude is not { } longitude || !MapCell.IsInPhilippines(latitude, longitude))
        {
            return ServiceResult.Invalid(nameof(form.Latitude), "report_spot_error");
        }

        var report = found.Value;
        if (!report.RowVersion.SequenceEqual(form.RowVersion ?? []))
        {
            // Saving would refuse it too, but only after the new photo was opened and drawn.
            return ServiceResult.Fail(ServiceError.Conflict, "report_error_changed");
        }

        var now = time.GetUtcNow();
        if (form.KindCode != report.KindCode)
        {
            var kind = await db.ProblemKinds.SingleOrDefaultAsync(k => k.Code == form.KindCode && k.IsActive, cancellationToken);
            if (kind is null)
            {
                return ServiceResult.Invalid(nameof(form.KindCode), "share_report_pick_first");
            }

            ChangeKind(report, kind, now);
        }

        if (form.Photo is not null)
        {
            var cleaned = await CleanPhotoAsync(userId, form.Photo, cancellationToken);
            if (!cleaned.Succeeded)
            {
                return cleaned;
            }

            if (report.Photo is null)
            {
                db.ReportPhotos.Add(ToEntity(cleaned.Value, report, userId, now));
            }
            else
            {
                Replace(report.Photo, cleaned.Value, userId, now);
            }
        }
        else if (form.RemovePhoto && report.Photo is not null)
        {
            db.ReportPhotos.Remove(report.Photo);
        }

        if (latitude != report.Location.Y || longitude != report.Location.X)
        {
            report.Location = GeoShapes.Point(longitude, latitude);
            report.AreaCode = await areas.FindCodeAsync(latitude, longitude, cancellationToken);
        }

        report.StreetKey = form.StreetKey;
        report.Note = CleanNote(form.Note);
        report.UpdatedAt = now;
        db.Entry(report).Property(r => r.RowVersion).OriginalValue = form.RowVersion ?? [];
        return await SaveOwnChangeAsync("report_saved_message", cancellationToken);
    }

    /// <summary>Another kind may stay for a shorter or longer time, or need more people to confirm it.</summary>
    private static void ChangeKind(Report report, ProblemKind kind, DateTimeOffset now)
    {
        var isHeld = report.Status == ReportStatus.Held;
        var wasTrusted = report.TrustedOrigin;
        (report.KindCode, report.Kind, report.Tier) = (kind.Code, kind, kind.Tier);
        report.Status = isHeld ? ReportStatus.Held : ReportRules.FirstStatus(kind.Tier, wasTrusted, busyArea: false);
        report.TrustedOrigin = report.Status == ReportStatus.Open;
        report.ExpiresAt = null;
        report.ExpiresAt = ReportRules.ExtendedExpiry(ReportState.Of(report), now);
    }

    public async Task<ServiceResult<ReportToDelete>> GetForDeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var found = await FindOwnAsync(userId, id, cancellationToken);
        return found.Succeeded
            ? ServiceResult<ReportToDelete>.Ok(new ReportToDelete(id, found.Value.Kind!, found.Value.RowVersion))
            : ServiceResult<ReportToDelete>.Fail(found.Error, found.MessageKey!);
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[]? rowVersion, CancellationToken cancellationToken = default)
    {
        var found = await FindOwnAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        db.Entry(found.Value).Property(r => r.RowVersion).OriginalValue = rowVersion ?? [];
        db.Reports.Remove(found.Value);
        return await SaveOwnChangeAsync("report_deleted_message", cancellationToken);
    }

    private async Task<ServiceResult> SaveOwnChangeAsync(string successKey, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(successKey);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || SqlErrors.IsDuplicate(error))
        {
            // Forget this try, so the page can show the row as it is stored.
            db.ChangeTracker.Clear();
            return ServiceResult.Fail(ServiceError.Conflict, "report_error_changed");
        }
    }

    /// <summary>The person's own report, as long as nobody else relies on it.</summary>
    private async Task<ServiceResult<Report>> FindOwnAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var report = await db.Reports.Include(r => r.Kind).Include(r => r.Photo)
            .SingleOrDefaultAsync(r => r.Id == id && r.ReporterId == userId, cancellationToken);
        if (report is null)
        {
            return ServiceResult<Report>.Fail(ServiceError.NotFound, "error_not_found");
        }

        var isTouched = report.Status == ReportStatus.Verified
            || await db.ReportVotes.AnyAsync(v => v.ReportId == id, cancellationToken)
            || await db.Repairs.AnyAsync(r => r.ReportId == id, cancellationToken)
            || await db.Reports.AnyAsync(r => r.MergedIntoId == id, cancellationToken);
        return isTouched
            ? ServiceResult<Report>.Fail(ServiceError.Conflict, "report_error_checked")
            : ServiceResult<Report>.Ok(report);
    }

    private async Task<ServiceResult<Report>> FindEditableAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var found = await FindOwnAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        var report = found.Value;
        var isOver = report.ClosedAt is not null || (report.Tier == ProblemTier.Temporary && report.ExpiresAt <= time.GetUtcNow());
        var isUndecided = report.Status is ReportStatus.Open or ReportStatus.Unconfirmed or ReportStatus.Pending or ReportStatus.Held;
        return isUndecided && !isOver
            ? found
            : ServiceResult<Report>.Fail(ServiceError.Conflict, "report_error_checked");
    }

    public async Task<IReadOnlyList<MapReport>> GetForMapAsync(MapCell cell, CancellationToken cancellationToken = default)
    {
        var box = BoxAround(cell);
        var rows = await db.Reports.AsNoTracking().WhereLive(time.GetUtcNow())
            .Where(r => r.PublicLocation.Intersects(box))
            .OrderByDescending(r => r.CreatedAt).Take(300)
            .Select(r => new { r.Id, r.KindCode, r.Tier, r.Status, r.PublicLocation })
            .ToListAsync(cancellationToken);

        // By id: the order they came in would tell which one is new.
        return [.. rows.OrderBy(r => r.Id).Select(r => new MapReport(
            r.Id, r.KindCode, r.Tier == ProblemTier.Permanent, r.Status is ReportStatus.Open or ReportStatus.Verified,
            r.PublicLocation.X, r.PublicLocation.Y))];
    }

    public async Task<IReadOnlyList<MapFlood>> GetFloodsAsync(MapCell cell, CancellationToken cancellationToken = default)
    {
        var box = BoxAround(cell);
        var spots = await db.Reports.AsNoTracking().WhereLive(time.GetUtcNow())
            .Where(r => r.KindCode == "flooding" && r.PublicLocation.Intersects(box)
                && (r.Status == ReportStatus.Open || r.Status == ReportStatus.Verified))
            .OrderByDescending(r => r.CreatedAt).Take(200)
            .Select(r => r.PublicLocation)
            .ToListAsync(cancellationToken);
        return [.. spots.Select(p => new MapFlood(ReportRules.SnapTo(p.X, FloodGridDegrees), ReportRules.SnapTo(p.Y, FloodGridDegrees)))
            .Distinct().OrderBy(f => f.Lon).ThenBy(f => f.Lat)];
    }

    private static NetTopologySuite.Geometries.Polygon BoxAround(MapCell cell) => GeoShapes.Box(
        cell.West - CellMarginDegrees, cell.South - CellMarginDegrees, cell.East + CellMarginDegrees, cell.North + CellMarginDegrees);
}
