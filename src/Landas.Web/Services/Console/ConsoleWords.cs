using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>Text keys and marks for the console's states, the same in lists, files and on the map.</summary>
public static class ConsoleWords
{
    public static string StageKey(BarrierStage stage) => stage switch
    {
        BarrierStage.NeedsPlan => "console_stage_open",
        BarrierStage.Planned => "console_stage_scheduled",
        BarrierStage.StillThere => "console_stage_still_there",
        BarrierStage.Checking => "console_stage_checking",
        _ => "console_stage_resolved"
    };

    public static string GroupKey(BarrierGroup group) => group switch
    {
        BarrierGroup.NeedsPlan => "console_group_open",
        BarrierGroup.Planned => "console_group_planned",
        BarrierGroup.Checking => "console_group_checking",
        _ => "console_group_fixed"
    };

    public static string GroupEmptyKey(BarrierGroup group) => GroupKey(group) + "_empty";

    /// <summary>The number on the overview, in one sentence.</summary>
    public static string TallyKey(BarrierGroup group) => group switch
    {
        BarrierGroup.NeedsPlan => "console_tally_open",
        BarrierGroup.Planned => "console_tally_planned",
        BarrierGroup.Checking => "console_tally_checking",
        _ => "console_tally_fixed"
    };

    public static string StepKey(RepairStep step) => step switch
    {
        { Status: null } => "console_stage_still_there",
        { IsChange: true, Status: RepairStatus.Registered or RepairStatus.Scheduled } => "console_step_changed",
        { Status: RepairStatus.Registered } => "console_step_planned",
        { Status: RepairStatus.Scheduled } => "console_step_dated",
        { Status: RepairStatus.Done } => "console_step_done",
        _ => "console_stage_resolved"
    };

    /// <summary>The colour of the pin on the map.</summary>
    public static string MapTone(BarrierStage stage) => stage switch
    {
        BarrierStage.NeedsPlan or BarrierStage.StillThere => "warn",
        BarrierStage.Fixed => "ok",
        _ => "plain"
    };

    /// <summary>The colour of the icon beside a barrier.</summary>
    public static string RowTone(BarrierStage stage) => stage switch
    {
        BarrierStage.NeedsPlan or BarrierStage.StillThere => "warn",
        BarrierStage.Fixed => "jade",
        _ => "ok"
    };
}
