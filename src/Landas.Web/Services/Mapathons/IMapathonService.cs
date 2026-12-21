namespace Landas.Web.Services.Mapathons;

/// <summary>Mapathons: events where helpers check the streets of an area together.</summary>
public interface IMapathonService
{
    /// <summary>The mapathons everyone may see: open ones, ended ones, or the viewer's own.</summary>
    Task<PagedList<MapathonSummary>> ListAsync(MapathonFilter filter, Guid? viewerId, CancellationToken cancellationToken = default);

    /// <summary>One mapathon with its streets, or null when there is none. <c>CanManage</c> says what the viewer may change.</summary>
    Task<MapathonDetails?> GetAsync(Guid id, Guid? viewerId, CancellationToken cancellationToken = default);

    /// <summary>The cities and barangays this person may organize in, by name.</summary>
    Task<IReadOnlyList<AreaChoice>> AreaChoicesAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The first mapathons that are open now, for the Help out page.</summary>
    Task<IReadOnlyList<MapathonSummary>> OpenNowAsync(int count, CancellationToken cancellationToken = default);

    /// <summary>Checks the place of a mapathon, so the next step of the form can start from a good area.</summary>
    Task<ServiceResult> CheckPlaceAsync(Guid userId, MapathonPlace place, CancellationToken cancellationToken = default);

    /// <summary>Makes a mapathon with its streets. The organizer must hold the role in the area.</summary>
    Task<ServiceResult<Guid>> CreateAsync(Guid userId, NewMapathon input, CancellationToken cancellationToken = default);

    /// <summary>Changes the name, description and last day. The area and the streets stay as they were made.</summary>
    Task<ServiceResult> UpdateAsync(Guid userId, Guid id, MapathonChanges changes, CancellationToken cancellationToken = default);

    /// <summary>Ends a mapathon now. Answers already sent are kept.</summary>
    Task<ServiceResult> CloseAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Removes a mapathon with its streets and answers.</summary>
    Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);
}
