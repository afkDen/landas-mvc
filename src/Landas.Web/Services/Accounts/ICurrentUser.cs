using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Accounts;

/// <summary>The person making this request. Controllers pass their id to services.</summary>
public interface ICurrentUser
{
    /// <summary>Null when signed out.</summary>
    Guid? Id { get; }
    string? UserName { get; }
    bool IsSignedIn { get; }

    /// <summary>True when they hold this role anywhere. Ask <see cref="IAreaAccess"/> about one area.</summary>
    bool IsInRole(StaffRole role);

    /// <summary>The id, for actions behind <c>[Authorize]</c>.</summary>
    Guid RequireId();
}
