using System.ComponentModel.DataAnnotations;

namespace Landas.Web.Models.ViewModels;

/// <summary>What a person may change on the Settings page.</summary>
public class SettingsForm
{
    [Required, RegularExpression("en|fil")]
    public string Language { get; set; } = "en";

    [Required, RegularExpression("auto|light|dark|night")]
    public string Theme { get; set; } = "auto";

    [Required, RegularExpression("regular|large|double")]
    public string Text { get; set; } = "regular";

    [Display(Name = "settings_contrast_label")]
    public bool HighContrast { get; set; }

    [Display(Name = "settings_motion_label")]
    public bool Motion { get; set; } = true;
}
