using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Admin;

/// <summary>Asks the database if a person is an admin now. Their cookie may be older than a removed role.</summary>
public class AdminCheck(ApplicationDbContext db)
{
    public static readonly ServiceResult Refused = ServiceResult.Fail(ServiceError.Forbidden, "app_error_not_allowed");

    public Task<bool> IsAdminAsync(Guid userId, CancellationToken cancellationToken) =>
        db.RoleGrants.AnyAsync(g => g.UserId == userId && g.Role == StaffRole.Admin, cancellationToken);
}
