using System.ComponentModel.DataAnnotations;
using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Landas.Web.Models.ViewModels;

/// <summary>Step 1 of making a mapathon, and the fields that stay when it is changed later.</summary>
public class MapathonAboutForm
{
    [Display(Name = "console_mapathon_new_name_label")]
    [Required]
    [StringLength(80, MinimumLength = 3)]
    public string Name { get; set; } = "";

    [Display(Name = "mapathon_description_label")]
    [StringLength(500)]
    public string? Description { get; set; }

    [Display(Name = "console_mapathon_new_end_label")]
    [Required]
    public DateOnly? LastDay { get; set; }
}

/// <summary>
/// Step 2: where it is. The earlier answers travel in hidden fields. The area is a place from the list, and either a
/// shape from the map (<c>Shape</c>, a GeoJSON polygon), four typed corners, or nothing when the place is small.
/// </summary>
public class MapathonAreaForm : MapathonAboutForm
{
    [Display(Name = "mapathon_area_label")]
    [Required]
    [StringLength(10)]
    public string? AreaCode { get; set; }

    [StringLength(4000)]
    public string? Shape { get; set; }

    [Display(Name = "mapathon_west_label")]
    public double? West { get; set; }

    [Display(Name = "mapathon_south_label")]
    public double? South { get; set; }

    [Display(Name = "mapathon_east_label")]
    public double? East { get; set; }

    [Display(Name = "mapathon_north_label")]
    public double? North { get; set; }

    /// <summary>The places this person may organize in. Filled in by the controller, never bound.</summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Areas { get; set; } = [];

    public MapathonPlace ToPlace() => new(AreaCode ?? "", Shape, West, South, East, North);
}

/// <summary>Step 3: the streets, as the map sends them (key, name and line of each street).</summary>
public class MapathonStreetsForm : MapathonAreaForm
{
    [Display(Name = "mapathon_streets_label")]
    [StringLength(600_000)]
    public string? StreetsJson { get; set; }
}

/// <summary>Changing a mapathon that exists. The row version tells if someone else changed it first.</summary>
public class MapathonEditForm : MapathonAboutForm
{
    public Guid Id { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public MapathonChanges ToChanges() => new(Name, Description, LastDay ?? default, RowVersion);
}

/// <summary>Closing or deleting: which mapathon, and the version the person was looking at.</summary>
public class MapathonRowForm
{
    public Guid Id { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

/// <summary>One screen of a street check: the answer to one question.</summary>
public class CheckAnswerForm
{
    [Required(ErrorMessage = "community_audit_pick_one")]
    public string? Answer { get; set; }
}

/// <summary>A moderator's choice for each question that differs, by question id.</summary>
public class SettleForm
{
    public Dictionary<string, string> Picks { get; set; } = [];
}
