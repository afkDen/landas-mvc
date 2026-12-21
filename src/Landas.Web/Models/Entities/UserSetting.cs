namespace Landas.Web.Models.Entities;

public enum ThemeChoice
{
    Auto,
    Light,
    Dark,
    Night
}

/// <summary>A person's display and walking choices. One row per person; no row means the defaults.</summary>
public class UserSetting
{
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public ThemeChoice Theme { get; set; }
    public bool HighContrast { get; set; }

    /// <summary>Text size in percent, from 100 to 200.</summary>
    public int TextSize { get; set; } = 100;
    public bool Voice { get; set; } = true;
    public bool Vibration { get; set; } = true;

    /// <summary>The built-in needs in use while no <see cref="WalkingProfile"/> is active.</summary>
    public WalkingBase WalkingBase { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
