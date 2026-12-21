using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

public enum StepFreeAccess
{
    Unknown,
    Yes,
    Partly,
    No
}

/// <summary>A train station.</summary>
public class Station
{
    public Guid Id { get; set; }

    /// <summary>Stable name used in links, such as "mrt3-north-avenue".</summary>
    public string Slug { get; set; } = "";

    /// <summary>Short line id: lrt1, lrt2 or mrt3.</summary>
    public string Line { get; set; } = "";
    public string LineName { get; set; } = "";
    public string Name { get; set; } = "";
    public string? OtherNames { get; set; }
    public Point Location { get; set; } = null!;

    /// <summary>The city the station is in.</summary>
    public string? AreaCode { get; set; }
    public Area? Area { get; set; }

    /// <summary>Position along the line, from 1.</summary>
    public int Order { get; set; }
    public StepFreeAccess StepFree { get; set; }
    public string? OsmRef { get; set; }
    public List<Facility> Facilities { get; set; } = [];
}
