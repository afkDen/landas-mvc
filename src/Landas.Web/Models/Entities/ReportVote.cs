namespace Landas.Web.Models.Entities;

public enum VoteKind
{
    StillThere,
    Cleared
}

/// <summary>One person's answer to "is it still there?". A person has one vote per report.</summary>
public class ReportVote
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Report? Report { get; set; }
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public VoteKind Kind { get; set; }

    /// <summary>How much the vote counts, from the person's trust when they answered.</summary>
    public double Weight { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
