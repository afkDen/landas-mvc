using System.ComponentModel.DataAnnotations;

namespace Landas.Web.Models.ViewModels;

/// <summary>Example fields for the /dev/ui page.</summary>
public class ShowcaseForm
{
    [Display(Name = "shell_saved_places"), Required, StringLength(40, MinimumLength = 3)]
    public string Place { get; set; } = "";

    [Display(Name = "share_report_title"), StringLength(200)]
    public string? Note { get; set; }

    [Display(Name = "settings_language_label"), Required]
    public string? Language { get; set; }

    [Display(Name = "settings_contrast_label")]
    public bool HighContrast { get; set; } = true;
}
