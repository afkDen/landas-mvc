using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Admin;

/// <summary>Text keys for roles, area levels and what staff did.</summary>
public static class AdminWords
{
    /// <summary>What the activity log can be narrowed to: the first part of an action and its text key.</summary>
    public static readonly IReadOnlyList<(string Subject, string Key)> Subjects =
    [
        ("repair", "admin_log_subject_repair"),
        ("evidence", "console_nav_exports"),
        ("report", "admin_log_subject_report"),
        ("photo", "admin_log_subject_photo"),
        ("role", "console_admin_roles"),
        ("area", "console_admin_areas"),
        ("kind", "console_admin_kinds"),
        ("account", "admin_log_subject_account")
    ];

    public static string RoleKey(StaffRole role) => role switch
    {
        StaffRole.Officer => "console_role_officer",
        StaffRole.Moderator => "console_role_moderator",
        StaffRole.VenueManager => "console_role_venue",
        StaffRole.Organizer => "console_role_organiser",
        _ => "console_role_admin"
    };

    public static string LevelKey(AreaLevel level) => level switch
    {
        AreaLevel.Region => "admin_level_region",
        AreaLevel.Province => "admin_level_province",
        AreaLevel.City => "admin_level_city",
        AreaLevel.Municipality => "admin_level_municipality",
        _ => "admin_level_barangay"
    };

    /// <summary>Who did it, when there is no account name to show.</summary>
    public static string ActorKey(ActivityRow row) =>
        row.HasActor ? "admin_log_account_gone" : row.Role is null ? "console_log_walker" : "console_log_system";

    public static string TierKey(ProblemTier tier) =>
        tier == ProblemTier.Temporary ? "admin_kind_tier_temporary" : "admin_kind_tier_permanent";

    public static string ActionKey(string action) => action switch
    {
        "repair.plan" => "console_log_plan",
        "repair.edit" => "admin_log_plan_changed",
        "repair.done" => "console_log_done",
        "repair.delete" => "admin_log_plan_deleted",
        "role.grant" => "console_log_grant",
        "role.revoke" => "console_log_revoke",
        "area.create" => "admin_log_area_added",
        "area.edit" => "admin_log_area_changed",
        "area.delete" => "admin_log_area_deleted",
        "kind.create" => "admin_log_kind_added",
        "kind.edit" => "admin_log_kind_changed",
        "kind.switch_off" => "admin_log_kind_off",
        "kind.delete" => "admin_log_kind_deleted",
        _ => action.Split('.')[0] switch
        {
            "evidence" => "console_log_export",
            "report" => "console_log_moderation",
            "photo" => "console_log_photo",
            "account" => "console_log_account",
            "station" or "facility" or "venue" => "console_log_place",
            "mapathon" or "check" => "admin_log_mapathon",
            _ => "console_log_other"
        }
    };
}
