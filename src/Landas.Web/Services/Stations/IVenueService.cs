namespace Landas.Web.Services.Stations;

/// <summary>What a person types about a building.</summary>
/// <param name="OsmRef">The building's id on the community map, such as "w402882918".</param>
/// <param name="Latitude">Where the entrance without steps is.</param>
public sealed record VenueInput(string OsmRef, string Name, string? Hours, double Latitude, double Longitude);

public sealed record VenueRow(Guid Id, string Name, string? Hours, string? AreaName);

public sealed record VenueList(IReadOnlyList<VenueRow> Rows, string? Search, int Page, int PageCount);

public sealed record VenueView(
    Guid Id, string OsmRef, string Name, string? Hours, double? Latitude, double? Longitude, string? AreaName,
    DateTimeOffset UpdatedAt, byte[] RowVersion);

/// <summary>
/// Malls and other buildings: opening hours and the entrance without steps. Admins add and delete them. Venue managers
/// keep the ones in their area up to date.
/// </summary>
public interface IVenueService
{
    Task<bool> CanAddAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<VenueList> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default);
    Task<ServiceResult<VenueView>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);
    Task<ServiceResult<Guid>> CreateAsync(Guid userId, VenueInput input, CancellationToken cancellationToken = default);
    Task<ServiceResult> UpdateAsync(Guid userId, Guid id, VenueInput input, byte[] rowVersion, CancellationToken cancellationToken = default);
    Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);
}
