using Landas.Web.Services.Walkers;

namespace Landas.Web.Services.Map;

/// <summary>What a page tells the map screens about this visit. client/src/app/context.ts reads it.</summary>
/// <param name="Needs">The walking needs in use on the account, or null for a visitor without one.</param>
public sealed record MapContext(
    MapUser? User,
    string Language,
    string Theme,
    ActiveNeeds? Needs,
    IReadOnlyList<MapSavedPlace> SavedPlaces,
    string AntiforgeryToken);

public sealed record MapUser(string Name);
