using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Activity;

/// <summary>Records staff actions.</summary>
public interface IActivityLog
{
    /// <summary>
    /// Adds a row that the caller's own <c>SaveChangesAsync</c> stores, so a change and its record are saved together.
    /// </summary>
    /// <param name="actorId">Who did it. Null for a person's own account actions.</param>
    /// <param name="role">The role they used.</param>
    /// <param name="action">Short dotted name, such as "report.reject".</param>
    /// <param name="target">What it happened to, such as "report:{id}".</param>
    /// <param name="details">Extra facts. Never a position, a report note or a Hatid id.</param>
    void Add(Guid? actorId, StaffRole? role, string action, string? target = null, object? details = null);
}
