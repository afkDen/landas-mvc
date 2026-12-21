using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

public enum StreetTaskStatus
{
    /// <summary>Nobody has checked it.</summary>
    Open,

    /// <summary>One person has; it waits for a second.</summary>
    One,
    Agreed,

    /// <summary>Two people gave different answers; a moderator decides.</summary>
    Disputed,
    Resolved
}

/// <summary>One part of a street to check in a mapathon.</summary>
public class StreetTask
{
    public Guid Id { get; set; }
    public Guid MapathonId { get; set; }
    public Mapathon? Mapathon { get; set; }

    /// <summary>The street part on the map ("w914968159:5-6").</summary>
    public string StreetKey { get; set; } = "";

    /// <summary>Street name for lists, when the map knows it.</summary>
    public string? StreetName { get; set; }

    /// <summary>Where the street runs, so the map can draw it. Empty for streets made before lines were kept.</summary>
    public LineString? Line { get; set; }
    public StreetTaskStatus Status { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<StreetCheck> Checks { get; set; } = [];
}
