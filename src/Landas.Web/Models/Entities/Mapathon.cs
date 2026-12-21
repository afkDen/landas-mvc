using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

/// <summary>An event where helpers check the streets of an area together.</summary>
public class Mapathon
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }

    /// <summary>The streets to check are inside this shape.</summary>
    public MultiPolygon Boundary { get; set; } = null!;

    /// <summary>The city it is in; the organizer must hold a role there.</summary>
    public string AreaCode { get; set; } = "";
    public Area? Area { get; set; }
    public Guid? OrganizerId { get; set; }
    public ApplicationUser? Organizer { get; set; }
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsDemo { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<StreetTask> Tasks { get; set; } = [];
}
