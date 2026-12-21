using System.Text.RegularExpressions;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Admin;

public partial class AreaService(ApplicationDbContext db, AdminCheck admins, IActivityLog activity) : IAreaService
{
    private const string DemoPrefix = "99";

    private static readonly ServiceResult NotFound = ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
    private static readonly ServiceResult Changed = ServiceResult.Fail(ServiceError.Conflict, "admin_error_changed");
    private static readonly ServiceResult StillUsed = ServiceResult.Fail(ServiceError.Conflict, "admin_area_error_used");
    private static readonly ServiceResult CodeTaken = ServiceResult.Invalid(nameof(AreaForm.Code), "admin_area_error_taken");
    private static readonly ServiceResult WrongParent = ServiceResult.Invalid(nameof(AreaForm.Parent), "admin_area_error_parent");

    public async Task<AreaList> ListAsync(
        string? search, AreaLevel? level, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        search = search?.Trim();
        var found = db.Areas.AsNoTracking()
            .Where(a => level == null || a.Level == level)
            .Where(a => string.IsNullOrEmpty(search) || a.Name.Contains(search) || a.Code.StartsWith(search));
        var total = await found.CountAsync(cancellationToken);
        var rows = await ToRows(found.OrderBy(a => a.Name).ThenBy(a => a.Code)
                .Skip((PagerPage.For(page, total, pageSize).Page - 1) * pageSize).Take(pageSize))
            .ToListAsync(cancellationToken);
        return new AreaList(rows, total);
    }

    public async Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken = default) =>
        await db.Areas.AsNoTracking().OrderBy(a => a.Name).Select(a => a.Name + " (" + a.Code + ")").ToListAsync(cancellationToken);

    public async Task<string?> FindCodeAsync(string? typed, CancellationToken cancellationToken = default)
    {
        typed = typed?.Trim();
        if (string.IsNullOrEmpty(typed))
        {
            return null;
        }

        var number = AreaNumber().Match(typed);
        var matches = number.Success
            ? await db.Areas.Where(a => a.Code == number.Value).Select(a => a.Code).ToListAsync(cancellationToken)
            : await db.Areas.Where(a => a.Name == typed).Select(a => a.Code).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    public async Task<AreaDetails?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var row = await ToRows(db.Areas.AsNoTracking().Where(a => a.Code == code)).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var parentCode = await db.Areas.Where(a => a.Code == code).Select(a => a.ParentCode).SingleAsync(cancellationToken);
        return new AreaDetails(row, parentCode, await CountUsesAsync(code, cancellationToken));
    }

    public async Task<AreaForm?> GetFormAsync(string code, CancellationToken cancellationToken = default) =>
        await db.Areas.AsNoTracking().Where(a => a.Code == code)
            .Select(a => new AreaForm
            {
                Code = a.Code,
                Name = a.Name,
                Level = a.Level,
                Parent = a.Parent == null ? null : a.Parent.Name + " (" + a.Parent.Code + ")",
                RowVersion = a.RowVersion
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ServiceResult> CreateAsync(Guid adminId, AreaForm form, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        if (await db.Areas.AnyAsync(a => a.Code == form.Code, cancellationToken))
        {
            return CodeTaken;
        }

        var parentCode = await FindCodeAsync(form.Parent, cancellationToken);
        if (parentCode is null && !string.IsNullOrWhiteSpace(form.Parent))
        {
            return WrongParent;
        }

        db.Areas.Add(new Area
        {
            Code = form.Code,
            Name = form.Name.Trim(),
            Level = form.Level!.Value,
            ParentCode = parentCode,
            IsDemo = form.Code.StartsWith(DemoPrefix, StringComparison.Ordinal)
        });
        activity.Add(adminId, StaffRole.Admin, "area.create", $"area:{form.Code}", new { form.Name, parentCode });
        return await SaveAsync("admin_area_added", CodeTaken, cancellationToken);
    }

    public async Task<ServiceResult> EditAsync(Guid adminId, string code, AreaForm form, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        var area = await db.Areas.SingleOrDefaultAsync(a => a.Code == code, cancellationToken);
        if (area is null)
        {
            return NotFound;
        }

        var parentCode = await FindCodeAsync(form.Parent, cancellationToken);
        var parentIsWrong = parentCode is null
            ? !string.IsNullOrWhiteSpace(form.Parent)
            : await IsInsideAsync(parentCode, code, cancellationToken);
        if (parentIsWrong)
        {
            return WrongParent;
        }

        (area.Name, area.Level, area.ParentCode) = (form.Name.Trim(), form.Level!.Value, parentCode);
        db.Entry(area).Property(a => a.RowVersion).OriginalValue = form.RowVersion;
        activity.Add(adminId, StaffRole.Admin, "area.edit", $"area:{code}", new { area.Name, parentCode });
        return await SaveAsync("admin_area_saved", Changed, cancellationToken);
    }

    public async Task<ServiceResult> DeleteAsync(
        Guid adminId, string code, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        var area = await db.Areas.SingleOrDefaultAsync(a => a.Code == code, cancellationToken);
        if (area is null)
        {
            return NotFound;
        }

        if ((await CountUsesAsync(code, cancellationToken)).Any)
        {
            return StillUsed;
        }

        db.Entry(area).Property(a => a.RowVersion).OriginalValue = rowVersion;
        db.Areas.Remove(area);
        activity.Add(adminId, StaffRole.Admin, "area.delete", $"area:{code}", new { area.Name });
        return await SaveAsync("admin_area_deleted", Changed, cancellationToken);
    }

    private static IQueryable<AreaRow> ToRows(IQueryable<Area> areas) => areas.Select(a => new AreaRow(
        a.Code, a.Name, a.Level, a.Parent == null ? null : a.Parent.Name, a.Boundary != null, a.IsDemo));

    private async Task<AreaUses> CountUsesAsync(string code, CancellationToken cancellationToken) => new(
        await db.Areas.CountAsync(a => a.ParentCode == code, cancellationToken),
        await db.RoleGrants.CountAsync(g => g.AreaCode == code, cancellationToken),
        await db.Reports.CountAsync(r => r.AreaCode == code, cancellationToken),
        await db.Repairs.CountAsync(r => r.AreaCode == code, cancellationToken)
            + await db.Stations.CountAsync(s => s.AreaCode == code, cancellationToken)
            + await db.Venues.CountAsync(v => v.AreaCode == code, cancellationToken)
            + await db.Mapathons.CountAsync(m => m.AreaCode == code, cancellationToken)
            + await db.WeatherNotices.CountAsync(n => n.AreaCode == code, cancellationToken));

    /// <summary>Walks up from an area. An area cannot sit inside itself, directly or through others.</summary>
    private async Task<bool> IsInsideAsync(string code, string possibleParent, CancellationToken cancellationToken)
    {
        var parents = await db.Areas.AsNoTracking()
            .Select(a => new { a.Code, a.ParentCode })
            .ToDictionaryAsync(a => a.Code, a => a.ParentCode, cancellationToken);
        for (string? current = code; current is not null; current = parents.GetValueOrDefault(current))
        {
            if (current == possibleParent)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<ServiceResult> SaveAsync(string messageKey, ServiceResult whenRefused, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(messageKey);
        }
        catch (DbUpdateException error)
            when (error is DbUpdateConcurrencyException || SqlErrors.IsDuplicate(error) || SqlErrors.IsStillUsed(error))
        {
            db.ChangeTracker.Clear();
            return SqlErrors.IsStillUsed(error) ? StillUsed : whenRefused;
        }
    }

    [GeneratedRegex(@"\b\d{10}\b")]
    private static partial Regex AreaNumber();
}
