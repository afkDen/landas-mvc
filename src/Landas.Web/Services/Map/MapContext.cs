namespace Landas.Web.Services.Map;

/// <summary>What a page tells the map screens about this visit. client/src/app/context.ts reads it.</summary>
public sealed record MapContext(
    MapUser? User,
    string Language,
    string Theme,
    MapNeeds? Needs,
    IReadOnlyList<MapPlace> SavedPlaces,
    string AntiforgeryToken);

public sealed record MapUser(string Name);

/// <summary>The walking needs in use on the account.</summary>
/// <param name="Id">"custom:" and the row's own id.</param>
/// <param name="Base">"standard", "wheelchair", "cane_senior", "blind_low_vision" or "ligtas_night".</param>
/// <param name="MissingData">What to do where street details are missing: "optimistic" or "cautious".</param>
public sealed record MapNeeds(string Id, string Name, string Base, string MissingData, MapLimits Limits);

/// <summary>Limits a route must keep. Null means no limit.</summary>
public sealed record MapLimits(int? MaxInclinePermille, int? MinWidthCm, int? MaxKerbMm, bool StairsAllowed, double SpeedMps);

/// <param name="Id">The place's id in the search data, such as "n123", or "saved:" and the row's own id for a spot on the map.</param>
/// <param name="Shortcut">"home", "work" or null.</param>
public sealed record MapPlace(string Id, string Name, string Kind, string Area, double Lon, double Lat, string? Shortcut);
