using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;

namespace Landas.Web.Services.Mapathons;

/// <summary>Who may run a mapathon and who may settle its answers.</summary>
public class MapathonAccess(IAreaAccess areas)
{
    /// <summary>The organizer who made it, while they still hold the role in its area, and any admin.</summary>
    public async Task<bool> CanManageAsync(Guid userId, Mapathon mapathon, CancellationToken cancellationToken = default)
    {
        if (await areas.CanActAsync(userId, StaffRole.Admin, mapathon.AreaCode, cancellationToken))
        {
            return true;
        }

        return mapathon.OrganizerId == userId
            && await areas.CanActAsync(userId, StaffRole.Organizer, mapathon.AreaCode, cancellationToken);
    }

    /// <summary>The areas this moderator looks after, for lists of answers to settle.</summary>
    public Task<AreaScope> ScopeOfModeratorAsync(Guid userId, CancellationToken cancellationToken = default) =>
        areas.GetScopeAsync(userId, StaffRole.Moderator, cancellationToken);

    /// <summary>A moderator of the area the mapathon is in.</summary>
    public Task<bool> CanSettleAsync(Guid userId, string areaCode, CancellationToken cancellationToken = default) =>
        areas.CanActAsync(userId, StaffRole.Moderator, areaCode, cancellationToken);
}
