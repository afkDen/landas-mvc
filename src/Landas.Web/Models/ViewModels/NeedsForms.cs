using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Walkers;

namespace Landas.Web.Models.ViewModels;

/// <summary>
/// Making or changing a set of needs. The slope and the curb are typed in centimetres, as people measure them, and
/// stored the way the map reads them. A blank slope, path width or curb height means no limit.
/// </summary>
public class WalkingProfileForm
{
    [Display(Name = "needs_name")]
    [Required]
    [StringLength(IWalkingProfileService.NameMax)]
    public string Name { get; set; } = "";

    /// <summary>The ready-made set this one starts from. Its limits are the ones that show as "from a standard".</summary>
    [Display(Name = "needs_based_on")]
    public WalkingBase Base { get; set; }

    [Display(Name = "needs_rise")]
    [Range(0.0, 100.0)]
    public double? RiseCm { get; set; }

    [Display(Name = "needs_width")]
    [Range(1, 1000)]
    public int? WidthCm { get; set; }

    [Display(Name = "needs_curb")]
    [Range(0.0, 100.0)]
    public double? KerbCm { get; set; }

    [Display(Name = "needs_speed")]
    [Required]
    [Range(WalkingStandards.MinSpeed, WalkingStandards.MaxSpeed)]
    public double? SpeedMps { get; set; }

    [Display(Name = "needs_stairs")]
    public bool StairsAllowed { get; set; } = true;

    [Display(Name = "needs_missing")]
    public MissingDataChoice MissingData { get; set; }

    public byte[] RowVersion { get; set; } = [];

    /// <summary>A form that starts from the limits of a ready-made set.</summary>
    public static WalkingProfileForm StartingFrom(WalkingBase walkingBase) =>
        FromLimits(string.Empty, walkingBase, MissingDataChoice.Optimistic, WalkingStandards.For(walkingBase).Limits);

    public static WalkingProfileForm FromItem(WalkingProfileItem item) =>
        FromLimits(item.Name, item.Base, item.MissingData, item.Limits, item.RowVersion);

    public WalkingProfileInput ToInput() => new(
        Name, Base, MissingData,
        new WalkingLimits(
            RiseCm is { } rise ? (int)Math.Round(rise * 10) : null,
            WidthCm,
            KerbCm is { } kerb ? (int)Math.Round(kerb * 10) : null,
            StairsAllowed,
            SpeedMps ?? 0));

    private static WalkingProfileForm FromLimits(
        string name, WalkingBase walkingBase, MissingDataChoice missing, WalkingLimits limits, byte[]? rowVersion = null) => new()
    {
        Name = name,
        Base = walkingBase,
        MissingData = missing,
        RiseCm = limits.MaxInclinePermille / 10.0,
        WidthCm = limits.MinWidthCm,
        KerbCm = limits.MaxKerbMm / 10.0,
        SpeedMps = limits.SpeedMps,
        StairsAllowed = limits.StairsAllowed,
        RowVersion = rowVersion ?? []
    };
}

/// <summary>Everything the Needs page shows.</summary>
public record NeedsPage(
    bool SignedIn,
    WalkingBase InUse,
    WalkingProfileItem? Active,
    IReadOnlyList<WalkingProfileItem> Own,
    IReadOnlyList<LimitLine> Lines,
    MissingDataChoice MissingData,
    string? Back);

/// <summary>One of a person's own sets, with its limits in words.</summary>
public record NeedsDetails(WalkingProfileItem Item, IReadOnlyList<LimitLine> Lines);
