namespace Landas.Web.Models.Entities;

/// <summary>A staff role held by one person inside one area and every area below it.</summary>
public class RoleGrant
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public StaffRole Role { get; set; }

    /// <summary>Null only for an admin, who may act everywhere.</summary>
    public string? AreaCode { get; set; }
    public Area? Area { get; set; }

    /// <summary>Who gave the role. Not a foreign key: that account may be deleted later.</summary>
    public Guid? GrantedById { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
}
