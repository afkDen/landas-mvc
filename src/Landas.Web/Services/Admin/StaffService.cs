using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Admin;

public class StaffService(ApplicationDbContext db, IRoleGrantService grants, IAreaService areas) : IStaffService
{
    public async Task<StaffList> ListAsync(
        string? search, StaffRole? role, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        search = search?.Trim();
        var found = db.RoleGrants.AsNoTracking()
            .Where(g => role == null || g.Role == role)
            .Where(g => string.IsNullOrEmpty(search) || g.User!.UserName!.Contains(search) || g.Area!.Name.Contains(search));
        var total = await found.CountAsync(cancellationToken);
        var rows = await ToRows(found.OrderBy(g => g.User!.UserName).ThenBy(g => g.Role).ThenBy(g => g.AreaCode)
                .Skip((PagerPage.For(page, total, pageSize).Page - 1) * pageSize).Take(pageSize))
            .ToListAsync(cancellationToken);
        return new StaffList(rows, total);
    }

    public Task<StaffRow?> FindAsync(Guid grantId, CancellationToken cancellationToken = default) =>
        ToRows(db.RoleGrants.AsNoTracking().Where(g => g.Id == grantId)).SingleOrDefaultAsync(cancellationToken);

    public async Task<ServiceResult> GiveAsync(
        Guid adminId, string userName, StaffRole role, string? area, CancellationToken cancellationToken = default)
    {
        var name = userName.Trim().ToUpperInvariant();
        var userId = await db.Users.Where(u => u.NormalizedUserName == name)
            .Select(u => (Guid?)u.Id).SingleOrDefaultAsync(cancellationToken);
        if (userId is null)
        {
            return ServiceResult.Invalid(nameof(GiveRoleForm.UserName), "roles_error_account");
        }

        string? areaCode = null;
        if (role != StaffRole.Admin)
        {
            areaCode = await areas.FindCodeAsync(area, cancellationToken);
            if (areaCode is null)
            {
                return ServiceResult.Invalid(nameof(GiveRoleForm.Area), "roles_error_area");
            }

            // Reports are filed under their city, so these two would find nothing to do in a barangay.
            if (role is StaffRole.Officer or StaffRole.Moderator
                && await db.Areas.AnyAsync(a => a.Code == areaCode && a.Level == AreaLevel.Barangay, cancellationToken))
            {
                return ServiceResult.Invalid(nameof(GiveRoleForm.Area), "roles_error_barangay");
            }
        }

        return await grants.GrantAsync(adminId, userId.Value, role, areaCode, cancellationToken);
    }

    private static IQueryable<StaffRow> ToRows(IQueryable<RoleGrant> grants) => grants.Select(g => new StaffRow(
        g.Id, g.User!.UserName!, g.Role, g.Area == null ? null : g.Area.Name, g.Area != null && g.Area.IsDemo, g.GrantedAt));
}
