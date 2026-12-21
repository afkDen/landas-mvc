using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Stations;

/// <summary>One station in a manager's list.</summary>
public sealed record StationRow(string Slug, string Name, string LineName, IReadOnlyList<FacilityView> Facilities);

public sealed record StationList(IReadOnlyList<StationRow> Rows, string? Search, int Page, int PageCount);

/// <summary>A station with everything in it that can break.</summary>
/// <param name="OnMap">Walkers can open it. A made-up station is not on the map.</param>
public sealed record StationView(
    string Slug, string Name, string LineName, string? AreaName, IReadOnlyList<FacilityView> Facilities, bool CanEditList, bool OnMap);

/// <summary>One elevator, escalator, ramp or toilet and what is known about it now.</summary>
public sealed record FacilityView(
    Guid Id,
    string Key,
    FacilityKind Kind,
    string? Label,
    FacilityState State,
    FacilitySource? Source,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? PlannedFrom,
    DateTimeOffset? PlannedUntil,
    byte[] RowVersion);

/// <summary>A facility together with its station, for a page about that one thing.</summary>
public sealed record FacilityPage(FacilityView Facility, string StationSlug, string StationName, bool CanEditList);

/// <param name="Working">True for working, false for not working, null to leave the news as it is.</param>
/// <param name="RepairsFrom">First day of planned repairs. Null together with <paramref name="RepairsUntil"/> means none.</param>
/// <param name="RepairsUntil">Last day of planned repairs.</param>
public sealed record FacilityNews(bool? Working, DateOnly? RepairsFrom, DateOnly? RepairsUntil);

/// <summary>What the map shows about one facility. Times are UTC.</summary>
public sealed record FacilityStatusAnswer(
    FacilityKind Kind,
    string? Label,
    string Status,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? PlannedFrom,
    DateTimeOffset? PlannedUntil,
    FacilitySource? Source);
