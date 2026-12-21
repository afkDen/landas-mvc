using Landas.Web.Models.Entities;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Mapathons;

/// <summary>How far along the streets of a mapathon are.</summary>
public sealed record MapathonCounts(int Total, int Open, int One, int Agreed, int Disputed, int Resolved)
{
    /// <summary>Streets that two people checked and nothing is left to decide.</summary>
    public int Done => Agreed + Resolved;

    public int Left => Total - Done;

    public static MapathonCounts Of(IEnumerable<StreetTaskStatus> statuses)
    {
        var list = statuses.ToList();
        return new MapathonCounts(
            list.Count,
            list.Count(s => s == StreetTaskStatus.Open),
            list.Count(s => s == StreetTaskStatus.One),
            list.Count(s => s == StreetTaskStatus.Agreed),
            list.Count(s => s == StreetTaskStatus.Disputed),
            list.Count(s => s == StreetTaskStatus.Resolved));
    }
}

/// <summary>Which mapathons a list shows: "open" (the default), "ended" or "mine".</summary>
public sealed record MapathonFilter(string? Search = null, string Show = "open", int Page = 1);

/// <summary>One row of the list of mapathons.</summary>
public sealed record MapathonSummary(Guid Id, string Name, string AreaName, DateTimeOffset? EndsAt, bool IsEnded, int Total, int Done);

/// <summary>One street of a mapathon, as the page lists it.</summary>
public sealed record StreetRow(Guid Id, string Key, string? Name, StreetTaskStatus Status, bool CheckedByMe, LineString? Line);

/// <summary>Everything the page of one mapathon shows.</summary>
public sealed record MapathonDetails(
    Guid Id,
    string Name,
    string? Description,
    string AreaCode,
    string AreaName,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsEnded,
    bool IsDemo,
    MapathonCounts Counts,
    bool CanManage,
    byte[] RowVersion,
    MultiPolygon Boundary,
    IReadOnlyList<StreetRow> Streets,
    Guid? NextStreetId);

/// <summary>A city or barangay an organizer may start a mapathon in.</summary>
public sealed record AreaChoice(string Code, string Name, AreaLevel Level);

/// <summary>Where a mapathon is: the place it is in, and the area to walk, drawn, typed as a box, or the place itself.</summary>
public sealed record MapathonPlace(
    string AreaCode, string? ShapeGeoJson, double? West, double? South, double? East, double? North);

public sealed record NewMapathon(string Name, string? Description, DateOnly LastDay, MapathonPlace Place, string? StreetsJson);

public sealed record MapathonChanges(string Name, string? Description, DateOnly LastDay, byte[] RowVersion);
