using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Accounts;

/// <summary>Gives and removes staff roles. It keeps the area grants and the sign-in roles in step.</summary>
public interface IRoleGrantService
{
    /// <summary>Gives a role in an area. Only an admin has no area. Giving a role twice changes nothing.</summary>
    /// <param name="actorId">The admin doing it, or null for the seed.</param>
    Task<ServiceResult> GrantAsync(Guid? actorId, Guid userId, StaffRole role, string? areaCode, CancellationToken cancellationToken = default);

    /// <summary>Removes one grant. The last admin cannot be removed.</summary>
    Task<ServiceResult> RevokeAsync(Guid actorId, Guid grantId, CancellationToken cancellationToken = default);
}
