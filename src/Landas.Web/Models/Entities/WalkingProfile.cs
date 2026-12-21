namespace Landas.Web.Models.Entities;

/// <summary>The starting points for walking needs. In JSON they read "cane_senior" and so on.</summary>
public enum WalkingBase
{
    Standard,
    Wheelchair,
    CaneSenior,
    BlindLowVision,
    LigtasNight
}

public enum MissingDataChoice
{
    Cautious,
    Optimistic
}

/// <summary>A named set of walking needs with a person's own limits. Health information: only they can see it.</summary>
public class WalkingProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string Name { get; set; } = "";
    public WalkingBase Base { get; set; }
    public MissingDataChoice MissingData { get; set; }

    /// <summary>Steepest slope, in parts per thousand. Null means no limit.</summary>
    public int? MaxInclinePermille { get; set; }
    public int? MinWidthCm { get; set; }
    public int? MaxKerbMm { get; set; }
    public bool StairsAllowed { get; set; } = true;

    /// <summary>Walking speed in meters per second.</summary>
    public double SpeedMps { get; set; } = 1.2;

    /// <summary>The set in use. At most one per person; none means <see cref="UserSetting.WalkingBase"/>.</summary>
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
