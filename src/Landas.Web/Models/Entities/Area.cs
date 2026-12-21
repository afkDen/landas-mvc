using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

public enum AreaLevel
{
    Region,
    Province,
    City,
    Municipality,
    Barangay
}

/// <summary>A place on the government's list of areas (PSGC), such as a city. Staff act inside areas.</summary>
public class Area
{
    /// <summary>The ten-digit PSGC code. Demo areas start with 99.</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AreaLevel Level { get; set; }
    public string? ParentCode { get; set; }
    public Area? Parent { get; set; }

    /// <summary>Simplified outline, or null when it is not known.</summary>
    public MultiPolygon? Boundary { get; set; }
    public bool IsDemo { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
