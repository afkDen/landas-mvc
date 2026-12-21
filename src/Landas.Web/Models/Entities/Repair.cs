namespace Landas.Web.Models.Entities;

public enum RepairStatus
{
    /// <summary>A plan without a date.</summary>
    Registered,

    /// <summary>A plan with a date.</summary>
    Scheduled,

    /// <summary>The city office says the work is done. Walkers are asked if it is true.</summary>
    Done,

    /// <summary>Walkers confirmed the problem is gone.</summary>
    Resolved
}

/// <summary>A city office's plan to fix a confirmed problem. A report has at most one.</summary>
public class Repair
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Report? Report { get; set; }
    public string AreaCode { get; set; } = "";
    public Area? Area { get; set; }
    public RepairStatus Status { get; set; }
    public Guid? OfficerId { get; set; }
    public ApplicationUser? Officer { get; set; }
    public DateOnly? PlannedFor { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<RepairUpdate> Updates { get; set; } = [];
}
