using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Admin;

/// <param name="Who">The account name, or null when the account is gone or was never kept.</param>
/// <param name="HasActor">False for a person's own account actions and for what the app did by itself.</param>
/// <param name="About">The person, area or kind it was about, when it has a name.</param>
public sealed record ActivityRow(string Action, StaffRole? Role, string? Who, bool HasActor, string? About, DateTimeOffset At);

public sealed record ActivityPage(IReadOnlyList<ActivityRow> Items, int Total);

/// <summary>Reads the activity log, newest first.</summary>
public interface IActivityHistory
{
    /// <param name="subject">The first part of an action, such as "repair", or null for all.</param>
    /// <param name="who">Part of an account name.</param>
    Task<ActivityPage> ListAsync(string? subject, string? who, int page, int pageSize, CancellationToken cancellationToken = default);
}
