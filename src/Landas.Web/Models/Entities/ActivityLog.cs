namespace Landas.Web.Models.Entities;

/// <summary>
/// One staff action. Rows are only ever added. Never put a walker's position, a report note or a Hatid id in here.
/// </summary>
public class ActivityLog
{
    public long Id { get; set; }

    /// <summary>
    /// Who did it. Not a foreign key, so the row stays when the account is deleted. Null for a person's own account
    /// actions.
    /// </summary>
    public Guid? ActorId { get; set; }
    public StaffRole? Role { get; set; }

    /// <summary>What happened, such as "report.reject".</summary>
    public string Action { get; set; } = "";

    /// <summary>What it happened to, such as "report:..." or an area code.</summary>
    public string? Target { get; set; }

    /// <summary>Extra facts as JSON.</summary>
    public string? Details { get; set; }
    public DateTimeOffset At { get; set; }
}
