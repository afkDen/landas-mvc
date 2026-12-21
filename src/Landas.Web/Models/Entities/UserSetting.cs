namespace Landas.Web.Models.Entities;

/// <summary>
/// A person's walking choice. One row per person; no row means the default. The look is kept in a cookie on each device.
/// </summary>
public class UserSetting
{
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary>The built-in needs in use while no <see cref="WalkingProfile"/> is active.</summary>
    public WalkingBase WalkingBase { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
