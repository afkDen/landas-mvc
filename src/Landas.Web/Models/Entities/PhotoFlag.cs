namespace Landas.Web.Models.Entities;

public enum PhotoFlagReason
{
    Person,
    Private,
    Unrelated,
    Offensive
}

/// <summary>A person saying a photo should not be shown. One flag per person per photo.</summary>
public class PhotoFlag
{
    public Guid Id { get; set; }
    public Guid PhotoId { get; set; }
    public ReportPhoto? Photo { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public PhotoFlagReason Reason { get; set; }
    public double Weight { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
