using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Stations;

/// <summary>
/// Stations and whether their elevators, escalators, ramps and toilets work. Anyone may read and any signed-in walker
/// may say if something works. Venue managers update stations in their area; admins also keep the list of things.
/// </summary>
public interface IStationService
{
    /// <summary>Status by facility id ("elevator-1"), or null when there is no such station.</summary>
    Task<IReadOnlyDictionary<string, FacilityStatusAnswer>?> GetStatusAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>A walker's answer to "Is it working?". Their name is not stored, because it would say where they were.</summary>
    Task<ServiceResult> SayAsync(
        Guid userId, string slug, string facilityId, bool working, CancellationToken cancellationToken = default);

    /// <summary>The stations this person may update.</summary>
    Task<StationList> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default);
    Task<ServiceResult<StationView>> GetAsync(Guid userId, string slug, CancellationToken cancellationToken = default);
    Task<ServiceResult<FacilityPage>> GetFacilityAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Station staff's news about one facility.</summary>
    Task<ServiceResult> UpdateStatusAsync(Guid userId, Guid id, FacilityNews news, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<ServiceResult> AddFacilityAsync(Guid userId, string slug, FacilityKind kind, string? label, CancellationToken cancellationToken = default);
    Task<ServiceResult> EditFacilityAsync(Guid userId, Guid id, FacilityKind kind, string? label, byte[] rowVersion, CancellationToken cancellationToken = default);
    Task<ServiceResult> DeleteFacilityAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);
}
