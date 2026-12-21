namespace Landas.Web.Models.Entities;

/// <summary>One line in the history of a repair. Never edited.</summary>
public class RepairUpdate
{
    public Guid Id { get; set; }
    public Guid RepairId { get; set; }
    public Repair? Repair { get; set; }
    public RepairStatus Status { get; set; }
    public Guid? OfficerId { get; set; }
    public ApplicationUser? Officer { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
