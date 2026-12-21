using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Admin;

public class ProblemKindService(ApplicationDbContext db, AdminCheck admins, IActivityLog activity) : IProblemKindService
{
    private static readonly ServiceResult NotFound = ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
    private static readonly ServiceResult Changed = ServiceResult.Fail(ServiceError.Conflict, "admin_error_changed");
    private static readonly ServiceResult CodeTaken = ServiceResult.Invalid(nameof(ProblemKindForm.Code), "admin_kind_error_taken");

    public async Task<IReadOnlyList<ProblemKind>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.ProblemKinds.AsNoTracking().OrderBy(k => k.SortOrder).ThenBy(k => k.Code).ToListAsync(cancellationToken);

    public async Task<ProblemKindDetails?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var kind = await db.ProblemKinds.AsNoTracking().SingleOrDefaultAsync(k => k.Code == code, cancellationToken);
        return kind is null ? null : new ProblemKindDetails(kind, await db.Reports.CountAsync(r => r.KindCode == code, cancellationToken));
    }

    public async Task<ProblemKindForm?> GetFormAsync(string code, CancellationToken cancellationToken = default) =>
        await db.ProblemKinds.AsNoTracking().Where(k => k.Code == code)
            .Select(k => new ProblemKindForm
            {
                Code = k.Code,
                NameEn = k.NameEn,
                NameFil = k.NameFil,
                HintEn = k.HintEn,
                HintFil = k.HintFil,
                Icon = k.Icon,
                Tier = k.Tier,
                LifespanHours = k.LifespanHours,
                SortOrder = k.SortOrder,
                IsActive = k.IsActive,
                RowVersion = k.RowVersion
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ServiceResult> CreateAsync(Guid adminId, ProblemKindForm form, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        if (await db.ProblemKinds.AnyAsync(k => k.Code == form.Code, cancellationToken))
        {
            return CodeTaken;
        }

        var kind = new ProblemKind { Code = form.Code };
        CopyForm(form, kind);
        db.ProblemKinds.Add(kind);
        activity.Add(adminId, StaffRole.Admin, "kind.create", $"kind:{kind.Code}", new { kind.NameEn });
        return await SaveAsync("admin_kind_added", CodeTaken, cancellationToken);
    }

    public async Task<ServiceResult> EditAsync(
        Guid adminId, string code, ProblemKindForm form, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        var kind = await db.ProblemKinds.SingleOrDefaultAsync(k => k.Code == code, cancellationToken);
        if (kind is null)
        {
            return NotFound;
        }

        // Reports copied the tier when they were made. Changing it now would treat old and new ones differently.
        if (form.Tier != kind.Tier && await db.Reports.AnyAsync(r => r.KindCode == code, cancellationToken))
        {
            return ServiceResult.Invalid(nameof(ProblemKindForm.Tier), "admin_kind_error_tier");
        }

        CopyForm(form, kind);
        db.Entry(kind).Property(k => k.RowVersion).OriginalValue = form.RowVersion;
        activity.Add(adminId, StaffRole.Admin, "kind.edit", $"kind:{code}", new { kind.NameEn, kind.IsActive });
        return await SaveAsync("admin_kind_saved", Changed, cancellationToken);
    }

    public async Task<ServiceResult> RemoveAsync(
        Guid adminId, string code, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(adminId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        var kind = await db.ProblemKinds.SingleOrDefaultAsync(k => k.Code == code, cancellationToken);
        if (kind is null)
        {
            return NotFound;
        }

        db.Entry(kind).Property(k => k.RowVersion).OriginalValue = rowVersion;
        if (await db.Reports.AnyAsync(r => r.KindCode == code, cancellationToken))
        {
            kind.IsActive = false;
            activity.Add(adminId, StaffRole.Admin, "kind.switch_off", $"kind:{code}");
            return await SaveAsync("admin_kind_switched_off", Changed, cancellationToken);
        }

        db.ProblemKinds.Remove(kind);
        activity.Add(adminId, StaffRole.Admin, "kind.delete", $"kind:{code}", new { kind.NameEn });
        return await SaveAsync("admin_kind_deleted", Changed, cancellationToken);
    }

    private static void CopyForm(ProblemKindForm form, ProblemKind kind)
    {
        kind.NameEn = form.NameEn.Trim();
        kind.NameFil = form.NameFil.Trim();
        kind.HintEn = form.HintEn.Trim();
        kind.HintFil = form.HintFil.Trim();
        kind.Icon = form.Icon;
        kind.Tier = form.Tier!.Value;

        // Only a temporary problem ends by itself.
        kind.LifespanHours = kind.Tier == ProblemTier.Temporary ? form.LifespanHours : null;
        kind.SortOrder = form.SortOrder!.Value;
        kind.IsActive = form.IsActive;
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
            return whenRefused;
        }
    }
}
