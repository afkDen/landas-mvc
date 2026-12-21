using Landas.Web.Models.ViewModels;

namespace Landas.Web.Services.Reports;

/// <summary>
/// What moderators look at and decide. Everything is limited to the areas the moderator has, nobody decides on their
/// own report, and every decision goes into the activity log.
/// </summary>
public interface IModerationService
{
    /// <summary>Held reports first, then permanent problems nobody confirmed yet.</summary>
    Task<WaitingReportsPage> GetReportsAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default);
    Task<WaitingPhotosPage> GetPhotosAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReportPair>> GetPairsAsync(Guid moderatorId, CancellationToken cancellationToken = default);

    /// <summary>Puts a held report on the map, or confirms a permanent problem.</summary>
    Task<ServiceResult> ApproveReportAsync(Guid moderatorId, Guid reportId, CancellationToken cancellationToken = default);
    Task<ServiceResult> RejectReportAsync(Guid moderatorId, Guid reportId, CancellationToken cancellationToken = default);

    Task<ServiceResult> ApprovePhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Refuses a waiting photo or takes down a flagged one. The picture is erased.</summary>
    Task<ServiceResult> RejectPhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Shows a flagged photo again and forgets its flags.</summary>
    Task<ServiceResult> KeepPhotoAsync(Guid moderatorId, Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Joins a duplicate to the report that stays. Its answers and photo move over.</summary>
    Task<ServiceResult> MergeAsync(Guid moderatorId, Guid duplicateId, Guid keepId, CancellationToken cancellationToken = default);
}
