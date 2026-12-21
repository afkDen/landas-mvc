using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Mapathons;

/// <summary>What a mapathon found out. Only the organizer who made it, and admins, may read it.</summary>
public interface IMapathonResultsService
{
    /// <summary>The streets with their verified answers, filtered by status, one page at a time.</summary>
    Task<ServiceResult<MapathonResultsPage>> GetAsync(
        Guid userId, Guid mapathonId, StreetTaskStatus? status, int page, CancellationToken cancellationToken = default);

    /// <summary>Every street as CSV. "Not sure" answers are never in it.</summary>
    Task<ServiceResult<CsvFile>> ExportCsvAsync(Guid userId, Guid mapathonId, CancellationToken cancellationToken = default);
}
