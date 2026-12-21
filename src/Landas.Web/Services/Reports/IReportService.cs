using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Geo;

namespace Landas.Web.Services.Reports;

/// <summary>What became of a new report.</summary>
/// <param name="ShownId">The report to open: another one when this pin joined it.</param>
public sealed record SentReport(Guid Id, Guid ShownId, bool IsHeld)
{
    public bool HasJoined => Id != ShownId;
}

/// <summary>A live report for the map. No reporter and no time, and the place is rounded.</summary>
public sealed record MapReport(Guid Id, string Hazard, bool Lasting, bool Confirmed, double Lon, double Lat);

/// <summary>A flooded spot that routes go around, rounded to a coarse grid.</summary>
public sealed record MapFlood(double Lon, double Lat);

/// <summary>Creates, shows, changes and deletes reports.</summary>
public interface IReportService
{
    Task<IReadOnlyList<ProblemKind>> GetKindsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a report. A pin close to a live report of the same kind joins it and counts as "still there". The same
    /// submission key sent twice gives back the first report.
    /// </summary>
    Task<ServiceResult<SentReport>> CreateAsync(Guid userId, ReportForm form, CancellationToken cancellationToken = default);

    Task<ReportListPage> GetListAsync(ReportFilter filter, CancellationToken cancellationToken = default);

    /// <summary>One report, or null when there is none or this visitor may not know about it.</summary>
    Task<ReportDetails?> GetDetailsAsync(Guid id, Guid? viewerId, CancellationToken cancellationToken = default);

    /// <summary>The person's own reports, newest first. The ones shown stop being "Updated" for the next visit.</summary>
    Task<MyReportsPage> GetMineAsync(Guid userId, int page, CancellationToken cancellationToken = default);

    /// <summary>The filled-in form. Only for the reporter, and only until someone else has checked the report.</summary>
    Task<ServiceResult<ReportForm>> GetForEditAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);
    Task<ServiceResult> UpdateAsync(Guid userId, Guid id, ReportForm form, CancellationToken cancellationToken = default);

    Task<ServiceResult<ReportToDelete>> GetForDeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);
    Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[]? rowVersion, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MapReport>> GetForMapAsync(MapCell cell, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MapFlood>> GetFloodsAsync(MapCell cell, CancellationToken cancellationToken = default);
}
