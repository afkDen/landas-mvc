using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

/// <summary>A mall or other building whose hours and step-free entrance a venue manager keeps up to date.</summary>
public class Venue
{
    public Guid Id { get; set; }

    /// <summary>OpenStreetMap id, such as "w402882918".</summary>
    public string OsmRef { get; set; } = "";
    public string Name { get; set; } = "";
    public string? HoursOverride { get; set; }
    public Point? AccessibleEntrance { get; set; }
    public string? AreaCode { get; set; }
    public Area? Area { get; set; }
    public Guid? UpdatedById { get; set; }
    public ApplicationUser? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
