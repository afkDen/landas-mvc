using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Landas.Web.Models.ViewModels;

/// <summary>What a walker fills in to report a problem or change their report.</summary>
public class ReportForm
{
    [Required(ErrorMessage = "share_report_pick_first"), StringLength(40)]
    public string KindCode { get; set; } = "";

    [Display(Name = "report_latitude"), Required(ErrorMessage = "report_spot_error")]
    [Range(4.5, 21.2, ErrorMessage = "report_spot_error")]
    public double? Latitude { get; set; }

    [Display(Name = "report_longitude"), Required(ErrorMessage = "report_spot_error")]
    [Range(116.9, 126.7, ErrorMessage = "report_spot_error")]
    public double? Longitude { get; set; }

    /// <summary>Set by the map when it knows the street part under the pin.</summary>
    [RegularExpression(@"w[0-9]{1,19}:[0-9]{1,9}-[0-9]{1,9}"), StringLength(64)]
    public string? StreetKey { get; set; }

    [Display(Name = "report_note_label"), StringLength(500)]
    public string? Note { get; set; }

    [Display(Name = "report_photo_label")]
    public IFormFile? Photo { get; set; }

    [Display(Name = "report_photo_remove_label")]
    public bool RemovePhoto { get; set; }

    /// <summary>Made with the empty form, so sending it twice makes one report.</summary>
    public Guid SubmissionKey { get; set; }

    public byte[]? RowVersion { get; set; }

    /// <summary>The choices to draw. Never read from the request.</summary>
    [BindNever, ValidateNever]
    public IReadOnlyList<ProblemKind> Kinds { get; set; } = [];

    [BindNever, ValidateNever]
    public Guid? PhotoId { get; set; }
}
