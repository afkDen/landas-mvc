using System.ComponentModel.DataAnnotations;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Landas.Web.Models.ViewModels;

/// <summary>Saving a place or changing one. A spot comes from the map, from typed numbers or from a station.</summary>
public class SavedPlaceForm
{
    [Display(Name = "saved_name_label")]
    [Required]
    [StringLength(200)]
    public string Name { get; set; } = "";

    [Display(Name = "saved_area_label")]
    [StringLength(200)]
    public string? AreaName { get; set; }

    [Display(Name = "saved_kind_label")]
    [RegularExpression("^[a-z_]{1,40}$")]
    public string Kind { get; set; } = "pin";

    [Display(Name = "saved_station_label")]
    [StringLength(80)]
    public string? StationSlug { get; set; }

    [Display(Name = "saved_lat_label")]
    [Range(4.0, 22.0)]
    public double? Latitude { get; set; }

    [Display(Name = "saved_lng_label")]
    [Range(116.0, 127.0)]
    public double? Longitude { get; set; }

    /// <summary>"home", "work" or empty.</summary>
    [Display(Name = "saved_use_as_label")]
    [RegularExpression("^(home|work)?$")]
    public string? UseAs { get; set; }

    public byte[] RowVersion { get; set; } = [];

    /// <summary>Made with the empty form, so pressing Save twice makes one place.</summary>
    public Guid SubmissionKey { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> StationItems { get; set; } = [];

    public SavedPlaceInput ToInput() => new(
        Name, AreaName, Kind, Latitude, Longitude, StationSlug,
        UseAs switch { "home" => Entities.PlaceShortcut.Home, "work" => Entities.PlaceShortcut.Work, _ => null }, SubmissionKey);
}

/// <summary>Carries what a phone kept, as JSON written by the page's own script.</summary>
public class KeepCopyForm
{
    [Required]
    [StringLength(200_000)]
    public string Copy { get; set; } = "";
}
