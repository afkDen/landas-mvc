using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Accounts;

/// <summary>The areas a person may act in with one role, including every area below them.</summary>
public sealed record AreaScope(bool Everywhere, IReadOnlyList<string> Codes)
{
    public bool IsEmpty => !Everywhere && Codes.Count == 0;

    public bool Covers(string? areaCode) => Everywhere || (areaCode is not null && Codes.Contains(areaCode));
}

/// <summary>Answers "may this person act here?" from the role grants in the database, never from the request.</summary>
public interface IAreaAccess
{
    /// <summary>True when the person holds the role (or is an admin) for this area or an area above it.</summary>
    Task<bool> CanActAsync(Guid userId, StaffRole role, string? areaCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// The person's whole scope, for list queries:
    /// <c>query.Where(r => scope.Everywhere || scope.Codes.Contains(r.AreaCode))</c>.
    /// </summary>
    Task<AreaScope> GetScopeAsync(Guid userId, StaffRole role, CancellationToken cancellationToken = default);
}
