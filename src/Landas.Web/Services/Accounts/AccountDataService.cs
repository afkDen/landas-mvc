using System.Data;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Activity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Accounts;

public class AccountDataService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IAccountService accounts,
    IActivityLog activity,
    TimeProvider time) : IAccountDataService
{
    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };

    public async Task<byte[]> ExportAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var export = new
        {
            ExportedAt = time.GetUtcNow(),
            Account = await db.Users.Where(u => u.Id == userId)
                .Select(u => new { u.UserName, u.DisplayName, u.Language, u.Trust, u.CreatedAt })
                .SingleAsync(cancellationToken),
            Settings = await db.UserSettings.Where(s => s.UserId == userId)
                .Select(s => new { s.Theme, s.HighContrast, s.TextSize, s.Voice, s.Vibration, s.WalkingBase, s.UpdatedAt })
                .SingleOrDefaultAsync(cancellationToken),
            Roles = await db.RoleGrants.Where(g => g.UserId == userId)
                .Select(g => new { g.Role, g.AreaCode, g.GrantedAt })
                .ToListAsync(cancellationToken),
            RecoveryCodes = await db.RecoveryCodes.Where(c => c.UserId == userId)
                .Select(c => new { c.CreatedAt, c.UsedAt })
                .ToListAsync(cancellationToken),
            Passkeys = (await users.GetPasskeysAsync((await users.FindByIdAsync(userId.ToString()))!))
                .Select(p => new { p.Name, p.CreatedAt }),
            SavedPlaces = await db.SavedPlaces.Where(p => p.UserId == userId)
                .Select(p => new
                {
                    p.Name, p.AreaName, p.Kind, p.Shortcut, Longitude = p.Location.X, Latitude = p.Location.Y, p.CreatedAt, p.UpdatedAt
                })
                .ToListAsync(cancellationToken),
            WalkingNeeds = await db.WalkingProfiles.Where(p => p.UserId == userId)
                .Select(p => new
                {
                    p.Name, p.Base, p.MissingData, p.MaxInclinePermille, p.MinWidthCm, p.MaxKerbMm, p.StairsAllowed, p.SpeedMps,
                    p.IsActive, p.CreatedAt, p.UpdatedAt
                })
                .ToListAsync(cancellationToken),
            Reports = await db.Reports.Where(r => r.ReporterId == userId)
                .Select(r => new
                {
                    r.Id, r.KindCode, r.Status, Longitude = r.Location.X, Latitude = r.Location.Y, r.Note, r.CreatedAt,
                    r.ExpiresAt, r.VerifiedAt, r.ClosedAt
                })
                .ToListAsync(cancellationToken),
            Photos = await db.ReportPhotos.Where(p => p.UploadedById == userId)
                .Select(p => new { p.Id, p.ReportId, p.Status, p.CreatedAt, p.ContentType, p.Content })
                .ToListAsync(cancellationToken),
            Votes = await db.ReportVotes.Where(v => v.UserId == userId)
                .Select(v => new { v.ReportId, v.Kind, v.CreatedAt })
                .ToListAsync(cancellationToken),
            PhotoFlags = await db.PhotoFlags.Where(f => f.UserId == userId)
                .Select(f => new { f.PhotoId, f.Reason, f.CreatedAt })
                .ToListAsync(cancellationToken),
            StreetChecks = await db.StreetChecks.Where(c => c.UserId == userId)
                .Select(c => new { c.StreetTask!.StreetKey, c.Kind, c.Answers, c.CreatedAt })
                .ToListAsync(cancellationToken),
            StationNews = await db.Facilities.Where(f => f.UpdatedById == userId)
                .Select(f => new { f.Key, f.Kind, f.Status, f.UpdatedAt })
                .ToListAsync(cancellationToken),
            ActiveHatidShares = await db.HatidShares.Where(s => s.OwnerId == userId)
                .Select(s => new { s.CreatedAt, s.DeadlineAt, s.ExpiresAt })
                .ToListAsync(cancellationToken)
        };
        return JsonSerializer.SerializeToUtf8Bytes(export, ExportJson);
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        var check = await accounts.CheckPasswordAsync(userId, password);
        if (!check.Succeeded)
        {
            return check;
        }

        try
        {
            return await DeleteOnceAsync(userId, cancellationToken);
        }
        catch (Exception error) when (SqlErrors.IsDeadlock(error))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }
    }

    private async Task<ServiceResult> DeleteOnceAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Serializable for an admin, so the last two admins cannot leave at the same moment. It locks many rows, so
        // everybody else gets an ordinary transaction.
        var admins = db.RoleGrants.Where(g => g.Role == StaffRole.Admin);
        var isAdmin = await admins.AnyAsync(g => g.UserId == userId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            isAdmin ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, cancellationToken);
        if (isAdmin && !await admins.AnyAsync(g => g.UserId != userId, cancellationToken))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "account_error_last_admin");
        }

        await RemoveNameFromSharedRowsAsync(userId, cancellationToken);
        activity.Add(null, null, "account.delete");
        await db.SaveChangesAsync(cancellationToken);

        // Saved places, needs, settings, recovery codes, passkeys, roles and shared walks go with the account.
        db.ChangeTracker.Clear();
        var user = await users.FindByIdAsync(userId.ToString());
        var deleted = await users.DeleteAsync(user!);
        if (!deleted.Succeeded)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "app_error_server");
        }

        await transaction.CommitAsync(cancellationToken);
        await accounts.SignOutAsync();
        return ServiceResult.Ok("settings_signin_deleted");
    }

    private async Task RemoveNameFromSharedRowsAsync(Guid userId, CancellationToken cancellationToken)
    {
        // A photo or note may show or name a person, so those go. The problem itself stays on the map.
        await db.ReportPhotos.Where(p => p.UploadedById == userId).ExecuteDeleteAsync(cancellationToken);
        await db.Reports.Where(r => r.ReporterId == userId).ExecuteUpdateAsync(
            set => set.SetProperty(r => r.ReporterId, (Guid?)null).SetProperty(r => r.Note, (string?)null), cancellationToken);

        await db.ReportVotes.Where(v => v.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.UserId, (Guid?)null), cancellationToken);
        await db.StreetChecks.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UserId, (Guid?)null), cancellationToken);
        await db.Mapathons.Where(m => m.OrganizerId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.OrganizerId, (Guid?)null), cancellationToken);
        await db.Repairs.Where(r => r.OfficerId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.OfficerId, (Guid?)null), cancellationToken);
        await db.RepairUpdates.Where(u => u.OfficerId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.OfficerId, (Guid?)null), cancellationToken);
        await db.Facilities.Where(f => f.UpdatedById == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.UpdatedById, (Guid?)null), cancellationToken);
        await db.Venues.Where(v => v.UpdatedById == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.UpdatedById, (Guid?)null), cancellationToken);
        await db.WeatherNotices.Where(n => n.SetById == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.SetById, (Guid?)null), cancellationToken);
    }
}
