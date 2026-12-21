using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Mapathons;

/// <summary>A street as the pages of a check need it.</summary>
public sealed record StreetToCheck(
    Guid TaskId,
    Guid MapathonId,
    string MapathonName,
    string StreetKey,
    string? StreetName,
    bool IsOpen,
    bool IsFull,
    bool CheckedByMe,
    MultiPolygon Boundary,
    LineString? Line);

/// <summary>A question the first two people answered differently.</summary>
public sealed record Conflict(string Question, string First, string Second);

/// <summary>A street waiting for a moderator. People are only "first" and "second", never named.</summary>
public sealed record DisputedStreet(
    Guid TaskId, Guid MapathonId, string MapathonName, string? StreetName, string StreetKey, IReadOnlyList<Conflict> Conflicts);
