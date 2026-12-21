using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

public enum PlaceShortcut
{
    Home,
    Work
}

/// <summary>A place a person keeps for later. Only they can see it.</summary>
public class SavedPlace
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Plain words for where it is, such as "Ermita, Manila".</summary>
    public string? AreaName { get; set; }

    /// <summary>What it is in search, such as "pin", "station" or "cafe".</summary>
    public string Kind { get; set; } = "pin";

    /// <summary>The id search gave it, when it came from search.</summary>
    public string? PlaceId { get; set; }
    public Point Location { get; set; } = null!;

    /// <summary>Home or work, or null for any other place. At most one of each.</summary>
    public PlaceShortcut? Shortcut { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
