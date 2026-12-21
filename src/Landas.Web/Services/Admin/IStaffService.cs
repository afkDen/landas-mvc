using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Admin;

/// <summary>One role of one person. <paramref name="AreaName"/> is null for an admin, who may act everywhere.</summary>
public sealed record StaffRow(Guid GrantId, string UserName, StaffRole Role, string? AreaName, bool IsDemoArea, DateTimeOffset GivenAt);

public sealed record StaffList(IReadOnlyList<StaffRow> Items, int Total);

/// <summary>The list of staff, and giving a role by account name and area name.</summary>
public interface IStaffService
{
    /// <param name="search">Part of an account name or an area name.</param>
    Task<StaffList> ListAsync(string? search, StaffRole? role, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<StaffRow?> FindAsync(Guid grantId, CancellationToken cancellationToken = default);

    /// <param name="area">What the admin typed or picked. Not used for an admin role.</param>
    Task<ServiceResult> GiveAsync(
        Guid adminId, string userName, StaffRole role, string? area, CancellationToken cancellationToken = default);
}
