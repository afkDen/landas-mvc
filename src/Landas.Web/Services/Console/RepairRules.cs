using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>Where a confirmed barrier is on its way to being fixed.</summary>
public enum BarrierStage
{
    /// <summary>Walkers confirmed it and nobody has planned a repair.</summary>
    NeedsPlan,

    /// <summary>A repair is planned.</summary>
    Planned,

    /// <summary>The city office said the work is done, but walkers say the problem is still there.</summary>
    StillThere,

    /// <summary>The city office said the work is done and walkers are being asked.</summary>
    Checking,

    /// <summary>Walkers confirmed it is gone.</summary>
    Fixed
}

/// <summary>
/// What an officer may do with a repair. An officer can say the work is done, but only walkers can say the problem is
/// gone, so no action here leads to <see cref="BarrierStage.Fixed"/>.
/// </summary>
public static class RepairRules
{
    /// <summary>How long a fixed barrier stays on the console.</summary>
    public const int FixedShownDays = 90;

    /// <summary>Null when the report is not a barrier an officer works on, such as one nobody confirmed.</summary>
    public static BarrierStage? StageOf(ReportStatus report, RepairStatus? repair) => (report, repair) switch
    {
        (ReportStatus.Verified, null) => BarrierStage.NeedsPlan,
        (ReportStatus.Verified, RepairStatus.Registered or RepairStatus.Scheduled) => BarrierStage.Planned,
        (ReportStatus.Verified, _) => BarrierStage.StillThere,
        (ReportStatus.Pending, RepairStatus.Done) => BarrierStage.Checking,
        (ReportStatus.Cleared, not null) => BarrierStage.Fixed,
        _ => null
    };

    /// <summary>While walkers are checking, the plan stays as it is. Their answers belong to that work.</summary>
    public static bool CanEdit(BarrierStage? stage) => stage is BarrierStage.Planned or BarrierStage.StillThere;

    public static bool CanMarkDone(BarrierStage? stage) => stage is BarrierStage.Planned or BarrierStage.StillThere;

    /// <summary>Only a plan whose work never started can be deleted. After that its history must stay.</summary>
    public static bool CanDelete(BarrierStage? stage, bool wasDoneBefore) => stage is BarrierStage.Planned && !wasDoneBefore;

    public static RepairStatus StatusFor(DateOnly? plannedFor) =>
        plannedFor is null ? RepairStatus.Registered : RepairStatus.Scheduled;
}
