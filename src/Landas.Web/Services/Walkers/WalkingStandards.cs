using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Walkers;

/// <summary>The limits a walker may set, in the units the map uses.</summary>
public record WalkingLimits(int? MaxInclinePermille, int? MinWidthCm, int? MaxKerbMm, bool StairsAllowed, double SpeedMps);

/// <summary>Where a ready-made limit comes from. <see cref="NameKey"/> is a text key; the page number is optional.</summary>
public record LimitSource(string NameKey, int? Page = null);

/// <summary>A ready-made set of needs: its limits and the source behind each one.</summary>
public record ReadyMadeNeeds(
    WalkingBase Base,
    WalkingLimits Limits,
    LimitSource Incline,
    LimitSource Width,
    LimitSource Kerb,
    LimitSource Stairs,
    LimitSource Speed);

/// <summary>
/// The five ready-made sets of needs and the sources behind their limits. The numbers are the ones the map uses when
/// it plans a walk, so a custom set starts from them.
/// </summary>
public static class WalkingStandards
{
    public const double MinSpeed = 0.1;
    public const double MaxSpeed = 10;

    private static readonly LimitSource NoLimit = new("needs_source_none");
    private static readonly LimitSource Proposal = new("needs_source_landas");
    private static readonly LimitSource Signals = new("needs_source_mutcd");

    // Building rules (BP 344, 2024): a 90 cm clear path and a curb lip of 19 mm. The page is in the published copy.
    private static readonly LimitSource ClearPath = new("needs_bp", 40);
    private static readonly LimitSource CurbLip = new("needs_bp", 35);

    private static readonly IReadOnlyDictionary<WalkingBase, ReadyMadeNeeds> Sets = new Dictionary<WalkingBase, ReadyMadeNeeds>
    {
        [WalkingBase.Standard] = new(WalkingBase.Standard, new(null, null, null, true, 1.2), NoLimit, NoLimit, NoLimit, Proposal, Signals),
        [WalkingBase.Wheelchair] = new(WalkingBase.Wheelchair, new(83, 90, 19, false, 1.0), Proposal, ClearPath, CurbLip, Proposal, Proposal),
        [WalkingBase.CaneSenior] = new(WalkingBase.CaneSenior, new(null, null, null, true, 0.9), NoLimit, NoLimit, NoLimit, Proposal, Signals),
        [WalkingBase.BlindLowVision] = new(WalkingBase.BlindLowVision, new(null, null, null, true, 1.0), NoLimit, NoLimit, NoLimit, Proposal, Proposal),
        [WalkingBase.LigtasNight] = new(WalkingBase.LigtasNight, new(null, null, null, true, 1.2), NoLimit, NoLimit, NoLimit, Proposal, Signals)
    };

    /// <summary>The order the pages list them in.</summary>
    public static IReadOnlyList<WalkingBase> All { get; } =
        [WalkingBase.Standard, WalkingBase.Wheelchair, WalkingBase.CaneSenior, WalkingBase.BlindLowVision, WalkingBase.LigtasNight];

    public static ReadyMadeNeeds For(WalkingBase walkingBase) => Sets[walkingBase];

    /// <summary>The name the map reads, such as "cane_senior".</summary>
    public static string WireName(WalkingBase walkingBase) =>
        System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(walkingBase.ToString());

    /// <summary>The text key of the plain name, such as "profile_base_cane_senior_name".</summary>
    public static string NameKey(WalkingBase walkingBase) => $"profile_base_{WireName(walkingBase)}_name";

    /// <summary>The icon in the sprite that stands for a set.</summary>
    public static string Icon(WalkingBase walkingBase) => walkingBase switch
    {
        WalkingBase.Wheelchair => "profile-wheelchair",
        WalkingBase.CaneSenior => "profile-cane",
        WalkingBase.BlindLowVision => "profile-low-vision",
        WalkingBase.LigtasNight => "profile-ligtas-night",
        _ => "profile-standard"
    };
}
