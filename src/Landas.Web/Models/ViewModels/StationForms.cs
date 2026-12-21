using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Stations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Landas.Web.Models.ViewModels;

/// <summary>Station staff's news about one elevator, escalator, ramp or toilet.</summary>
public class FacilityNewsForm
{
    /// <summary>"working", "not_working" or empty for no change.</summary>
    [Display(Name = "station_staff_status_label")]
    [RegularExpression("^(working|not_working)$")]
    public string? Status { get; set; }

    [Display(Name = "station_staff_repair_from_label"), DataType(DataType.Date)]
    [DisplayFormat(DataFormatString = "{0:yyyy-MM-dd}", ApplyFormatInEditMode = true)]
    public DateOnly? RepairsFrom { get; set; }

    [Display(Name = "station_staff_repair_until_label"), DataType(DataType.Date)]
    [DisplayFormat(DataFormatString = "{0:yyyy-MM-dd}", ApplyFormatInEditMode = true)]
    public DateOnly? RepairsUntil { get; set; }
    public byte[] RowVersion { get; set; } = [];

    /// <summary>What the page says about the facility. Never posted.</summary>
    public FacilityPage? Page { get; set; }

    public FacilityNews ToNews() => new(Status is null ? null : Status == "working", RepairsFrom, RepairsUntil);
}

/// <summary>What the thing is and where in the station it is.</summary>
public class FacilityForm
{
    [Display(Name = "venue_facility_kind_label")]
    [Required, EnumDataType(typeof(FacilityKind))]
    public FacilityKind? Kind { get; set; }

    [Display(Name = "venue_facility_where_label")]
    [StringLength(120)]
    public string? Label { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public IEnumerable<SelectListItem> Kinds { get; set; } = [];
    public string StationName { get; set; } = "";
    public string StationSlug { get; set; } = "";
}

/// <summary>A building: its hours and its entrance without steps.</summary>
public class VenueForm
{
    [Display(Name = "venue_name_label")]
    [Required, StringLength(200)]
    public string Name { get; set; } = "";

    [Display(Name = "venue_osm_label")]
    [Required, RegularExpression("^[nwr][0-9]{1,15}$", ErrorMessage = "venue_error_osm")]
    public string OsmRef { get; set; } = "";

    [Display(Name = "venue_hours_label")]
    [StringLength(200)]
    public string? Hours { get; set; }

    [Display(Name = "venue_latitude_label")]
    [Required, Range(4.0, 22.0)]
    public double? Latitude { get; set; }

    [Display(Name = "venue_longitude_label")]
    [Required, Range(116.0, 127.0)]
    public double? Longitude { get; set; }
    public byte[] RowVersion { get; set; } = [];

    /// <summary>Only admins say which building on the map this is.</summary>
    public bool CanChangeOsmRef { get; set; }

    public VenueInput ToInput() => new(OsmRef, Name, Hours, Latitude!.Value, Longitude!.Value);
}

/// <summary>What /venues shows: the person's stations and their buildings.</summary>
public sealed record StationsPage(StationList Stations, VenueList Venues);
