using System.Data;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Activity;
using Landas.Web.Services.Admin;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Accounts;

public class RoleGrantService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IActivityLog activity,
    AdminCheck admins,
    TimeProvider time) : IRoleGrantService
{
    public async Task<ServiceResult> GrantAsync(
        Guid? actorId, Guid userId, StaffRole role, string? areaCode, CancellationToken cancellationToken = default)
    {
        if (actorId is not null && !await admins.IsAdminAsync(actorId.Value, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        try
        {
            return await GrantOnceAsync(actorId, userId, role, areaCode, cancellationToken);
        }
        catch (DbUpdateException error) when (SqlErrors.IsDuplicate(error))
        {
            // The same button pressed twice, or the same role given for another area at that moment. Look again.
            db.ChangeTracker.Clear();
            return await GrantOnceAsync(actorId, userId, role, areaCode, cancellationToken);
        }
    }

    private async Task<ServiceResult> GrantOnceAsync(
        Guid? actorId, Guid userId, StaffRole role, string? areaCode, CancellationToken cancellationToken)
    {
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        areaCode = role == StaffRole.Admin ? null : areaCode;
        if (role != StaffRole.Admin && !await db.Areas.AnyAsync(a => a.Code == areaCode, cancellationToken))
        {
            return ServiceResult.Invalid("AreaCode", "roles_error_area");
        }

        if (await db.RoleGrants.AnyAsync(g => g.UserId == userId && g.Role == role && g.AreaCode == areaCode, cancellationToken))
        {
            return ServiceResult.Ok();
        }

        db.RoleGrants.Add(new RoleGrant
        {
            UserId = userId,
            Role = role,
            AreaCode = areaCode,
            GrantedById = actorId,
            GrantedAt = time.GetUtcNow()
        });
        activity.Add(actorId, StaffRole.Admin, "role.grant", $"user:{userId}", new { role = role.ToString(), areaCode });

        // The area grant and the role in the sign-in cookie must be saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (!await users.IsInRoleAsync(user, role.ToString()) && !(await users.AddToRoleAsync(user, role.ToString())).Succeeded)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }

        await transaction.CommitAsync(cancellationToken);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RevokeAsync(Guid actorId, Guid grantId, CancellationToken cancellationToken = default)
    {
        if (!await admins.IsAdminAsync(actorId, cancellationToken))
        {
            return AdminCheck.Refused;
        }

        try
        {
            return await RevokeOnceAsync(actorId, grantId, cancellationToken);
        }
        catch (Exception error) when (SqlErrors.IsDeadlock(error))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }
    }

    private async Task<ServiceResult> RevokeOnceAsync(Guid actorId, Guid grantId, CancellationToken cancellationToken)
    {
        // Serializable, so two admins who remove each other at the same moment cannot both count two admins.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var grant = await db.RoleGrants.Include(g => g.User).SingleOrDefaultAsync(g => g.Id == grantId, cancellationToken);
        if (grant is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        if (grant.Role == StaffRole.Admin && await db.RoleGrants.CountAsync(g => g.Role == StaffRole.Admin, cancellationToken) == 1)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "roles_error_last_admin");
        }

        var (user, role) = (grant.User!, grant.Role);
        db.RoleGrants.Remove(grant);
        activity.Add(actorId, StaffRole.Admin, "role.revoke", $"user:{user.Id}", new { role = role.ToString(), grant.AreaCode });

        await db.SaveChangesAsync(cancellationToken);
        if (!await db.RoleGrants.AnyAsync(g => g.UserId == user.Id && g.Role == role, cancellationToken))
        {
            await users.RemoveFromRoleAsync(user, role.ToString());
        }

        await transaction.CommitAsync(cancellationToken);
        return ServiceResult.Ok();
    }
}
