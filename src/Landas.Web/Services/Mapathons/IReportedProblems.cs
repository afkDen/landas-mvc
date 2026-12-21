namespace Landas.Web.Services.Mapathons;

/// <summary>One live problem for the "Reported problems" list on the Help out page.</summary>
public sealed record ReportedProblem(Guid Id, string KindName, string? AreaName, DateTimeOffset CreatedAt);

/// <summary>
/// A read-only view of the newest reported problems. It never shows who reported one. The reports pages own the full
/// list; this is only what the Help out page needs.
/// </summary>
public interface IReportedProblems
{
    Task<IReadOnlyList<ReportedProblem>> LatestAsync(int count, CancellationToken cancellationToken = default);
}
