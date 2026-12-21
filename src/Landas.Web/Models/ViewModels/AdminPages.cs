using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Admin;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Models.ViewModels;

public record RoleIndex(IReadOnlyList<StaffRow> Items, string? Search, StaffRole? Role, PagerPage Pager);

public record AreaIndex(IReadOnlyList<AreaRow> Items, string? Search, AreaLevel? Level, PagerPage Pager);

public record ActivityIndex(IReadOnlyList<ActivityRow> Items, string? Subject, string? Who, PagerPage Pager);

/// <summary>Gives a role to an account.</summary>
public class GiveRoleForm
{
    [Display(Name = "console_roles_handle_label")]
    [Required]
    [RegularExpression(AccountRules.UserNamePattern, ErrorMessage = "account_error_username_shape")]
    public string UserName { get; set; } = "";

    [Display(Name = "console_roles_role_label")]
    [Required]
    [EnumDataType(typeof(StaffRole))]
    public StaffRole? Role { get; set; }

    [Display(Name = "console_roles_area_label")]
    [StringLength(140)]
    public string? Area { get; set; }
}

public class AreaForm
{
    /// <summary>The number on the government's list. It never changes once the area exists.</summary>
    [Display(Name = "console_areas_col_code")]
    [Required]
    [RegularExpression("^[0-9]{10}$", ErrorMessage = "admin_area_error_code")]
    public string Code { get; set; } = "";

    [Display(Name = "console_areas_col_name")]
    [Required]
    [StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Display(Name = "admin_area_level")]
    [Required]
    [EnumDataType(typeof(AreaLevel))]
    public AreaLevel? Level { get; set; }

    [Display(Name = "admin_area_parent")]
    [StringLength(140)]
    public string? Parent { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

public class ProblemKindForm : IValidatableObject
{
    /// <summary>Icons an admin can pick. All of them are in the icon file.</summary>
    public static readonly string[] Icons =
    [
        "hazard-blocked-sidewalk", "hazard-broken-surface", "hazard-no-curb-ramp", "hazard-flooding", "hazard-construction",
        "hazard-light-out", "steps", "crossing-unmarked", "elevator", "ramp", "tactile-paving", "report"
    ];

    /// <summary>Used by the map and by stored reports. It never changes once the kind exists.</summary>
    [Display(Name = "admin_kind_code")]
    [Required]
    [RegularExpression("^[a-z][a-z_]{2,39}$", ErrorMessage = "admin_kind_error_code")]
    public string Code { get; set; } = "";

    [Display(Name = "admin_kind_name_en")]
    [Required]
    [StringLength(60)]
    public string NameEn { get; set; } = "";

    [Display(Name = "admin_kind_name_fil")]
    [Required]
    [StringLength(60)]
    public string NameFil { get; set; } = "";

    [Display(Name = "admin_kind_hint_en")]
    [Required]
    [StringLength(200)]
    public string HintEn { get; set; } = "";

    [Display(Name = "admin_kind_hint_fil")]
    [Required]
    [StringLength(200)]
    public string HintFil { get; set; } = "";

    [Display(Name = "admin_kind_icon")]
    [Required]
    public string Icon { get; set; } = "";

    [Display(Name = "admin_kind_tier")]
    [Required]
    [EnumDataType(typeof(ProblemTier))]
    public ProblemTier? Tier { get; set; }

    [Display(Name = "admin_kind_lifespan")]
    [Range(1, 720)]
    public int? LifespanHours { get; set; }

    [Display(Name = "admin_kind_order")]
    [Required]
    [Range(1, 999)]
    public int? SortOrder { get; set; }

    [Display(Name = "admin_kind_active")]
    public bool IsActive { get; set; } = true;

    public byte[] RowVersion { get; set; } = [];

    /// <summary>Rules that need more than one field. These texts are looked up here, not by the framework.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var text = validationContext.GetRequiredService<IStringLocalizer>();
        if (Tier == ProblemTier.Temporary && LifespanHours is null)
        {
            yield return new ValidationResult(text["admin_kind_error_lifespan"], [nameof(LifespanHours)]);
        }

        if (!Icons.Contains(Icon))
        {
            yield return new ValidationResult(text["admin_kind_error_icon"], [nameof(Icon)]);
        }
    }
}
