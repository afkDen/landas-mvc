using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Reports;

public class ReportPhotoService(ApplicationDbContext db, IAreaAccess areaAccess, IActivityLog activity, TimeProvider time)
    : IReportPhotoService
{
    public async Task<PhotoFile?> GetAsync(Guid photoId, Guid? viewerId, CancellationToken cancellationToken = default)
    {
        // Permission first, without reading the picture from the database.
        var photo = await db.ReportPhotos.AsNoTracking()
            .Where(p => p.Id == photoId && p.Status != PhotoStatus.Rejected)
            .Select(p => new
            {
                p.ContentType,
                IsApproved = p.Status == PhotoStatus.Approved && p.HiddenAt == null,
                IsOver = p.Report!.ClosedAt != null,
                p.Report.Status,
                p.UploadedById,
                p.Report.AreaCode
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (photo is null)
        {
            return null;
        }

        var isPublic = photo.IsApproved && !photo.IsOver && photo.Status is not (ReportStatus.Held or ReportStatus.Rejected);
        if (!isPublic && !await MaySeeHiddenAsync(viewerId, photo.UploadedById, photo.AreaCode, cancellationToken))
        {
            return null;
        }

        var content = await db.ReportPhotos.Where(p => p.Id == photoId).Select(p => p.Content).SingleAsync(cancellationToken);
        return new PhotoFile(content, photo.ContentType, isPublic);
    }

    private async Task<bool> MaySeeHiddenAsync(Guid? viewerId, Guid? uploaderId, string? areaCode, CancellationToken cancellationToken) =>
        viewerId is { } id
        && (id == uploaderId || await areaAccess.CanActAsync(id, StaffRole.Moderator, areaCode, cancellationToken));

    public async Task<ServiceResult> FlagAsync(
        Guid userId, Guid photoId, PhotoFlagReason reason, CancellationToken cancellationToken = default)
    {
        var thanks = ServiceResult.Ok("report_flag_thanks");
        var isShown = await db.ReportPhotos.AnyAsync(
            p => p.Id == photoId && p.Status == PhotoStatus.Approved && p.HiddenAt == null, cancellationToken);
        var person = await db.Users.FindAsync([userId], cancellationToken);
        if (!isShown || person is null || await db.PhotoFlags.AnyAsync(f => f.PhotoId == photoId && f.UserId == userId, cancellationToken))
        {
            return thanks;
        }

        var now = time.GetUtcNow();
        db.PhotoFlags.Add(new PhotoFlag
        {
            PhotoId = photoId,
            UserId = userId,
            Reason = reason,
            Weight = ReportRules.FlagWeight(person.Trust, person.CreatedAt, now),
            CreatedAt = now
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (SqlErrors.IsDuplicate(error) || SqlErrors.IsStillUsed(error))
        {
            // Sent twice at the same moment, or the photo was removed meanwhile.
            return thanks;
        }

        await HideWhenFlaggedEnoughAsync(photoId, now, cancellationToken);
        return thanks;
    }

    private async Task HideWhenFlaggedEnoughAsync(Guid photoId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var weights = await db.PhotoFlags.Where(f => f.PhotoId == photoId).Select(f => f.Weight).ToListAsync(cancellationToken);
        if (weights.Count < ReportRules.FlagPeopleNeeded || weights.Sum() < ReportRules.FlagWeightNeeded)
        {
            return;
        }

        var hidden = await db.ReportPhotos.Where(p => p.Id == photoId && p.HiddenAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.HiddenAt, now), cancellationToken);
        if (hidden > 0)
        {
            activity.Add(null, null, "photo.hidden_by_flags", $"photo:{photoId}");
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
