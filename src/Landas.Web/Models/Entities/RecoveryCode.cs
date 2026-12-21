namespace Landas.Web.Models.Entities;

/// <summary>A one-time code that gets a person back into their account. Only its hash is stored.</summary>
public class RecoveryCode
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}
