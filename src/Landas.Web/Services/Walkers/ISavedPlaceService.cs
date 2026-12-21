using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Walkers;

/// <summary>
/// What a person types or picks when they save a place. Give a spot, or a station to take the spot from. The key is made
/// with the empty form, so sending it twice makes one place.
/// </summary>
public record SavedPlaceInput(
    string Name,
    string? AreaName,
    string? Kind,
    double? Latitude,
    double? Longitude,
    string? StationSlug,
    PlaceShortcut? Shortcut,
    Guid SubmissionKey = default);

/// <summary>One saved place as the pages show it.</summary>
public record SavedPlaceItem(
    Guid Id,
    string Name,
    string? AreaName,
    string Kind,
    string? PlaceId,
    double Latitude,
    double Longitude,
    PlaceShortcut? Shortcut,
    DateTimeOffset UpdatedAt,
    byte[] RowVersion)
{
    /// <summary>The id the map knows this place by: the id search gave it, or one made from the saved row.</summary>
    public string MapId => PlaceId ?? $"saved-{Id:N}";
}

/// <summary>One page of a person's saved places. Home and work are kept apart from the rest.</summary>
public record SavedPlacePage(
    SavedPlaceItem? Home,
    SavedPlaceItem? Work,
    IReadOnlyList<SavedPlaceItem> Others,
    string? Search,
    int Page,
    int PageCount,
    int Total);

/// <summary>A saved place the way the map screens read it from the page.</summary>
public record MapSavedPlace(string Id, string Name, string Kind, string Area, double Lon, double Lat, bool FromDevice, bool Approx, string? Shortcut);

/// <summary>A train station a person can pick instead of typing a spot.</summary>
public record StationChoice(string Slug, string Name, string LineName);

/// <summary>A place found on a phone, kept when its owner says yes.</summary>
public record DevicePlace(string Name, string? Area, string? Kind, string? Id, double Latitude, double Longitude);

/// <summary>A person's saved places. Every call is for one person; nobody else's rows are ever seen or changed.</summary>
public interface ISavedPlaceService
{
    public const int PageSize = 10;
    public const int MaxPlaces = 200;

    Task<SavedPlacePage> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default);

    Task<ServiceResult<SavedPlaceItem>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);

    Task<ServiceResult<Guid>> CreateAsync(Guid userId, SavedPlaceInput input, CancellationToken cancellationToken = default);

    Task<ServiceResult> UpdateAsync(Guid userId, Guid id, SavedPlaceInput input, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Stations to choose from when a spot is not picked on the map, in line order.</summary>
    Task<IReadOnlyList<StationChoice>> ListStationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Everything the map needs to draw the places and the home and work shortcuts.</summary>
    Task<IReadOnlyList<MapSavedPlace>> ListForMapAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds places kept on a phone. A place already saved is skipped and so is a shortcut already set.
    /// Returns how many were added.
    /// </summary>
    Task<int> ImportAsync(Guid userId, IReadOnlyList<DevicePlace> places, DevicePlace? home, DevicePlace? work, CancellationToken cancellationToken = default);
}
