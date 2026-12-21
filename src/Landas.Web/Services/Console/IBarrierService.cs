using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>Which barriers to list. Checking and "still there" are repairs too, so they sit beside the planned ones.</summary>
public enum BarrierGroup
{
    NeedsPlan,
    Planned,
    Checking,
    Fixed
}

/// <summary>
/// A confirmed lasting problem as an officer sees it. It never holds the reporter, their note or the exact time.
/// </summary>
public sealed record BarrierItem(
    Guid ReportId,
    ProblemKind Kind,
    BarrierStage Stage,
    string AreaCode,
    string AreaName,
    string? Station,
    double Latitude,
    double Longitude,
    DateTimeOffset? ConfirmedAt,
    Guid? RepairId,
    DateOnly? PlannedFor,
    string? Note);

public sealed record BarrierList(IReadOnlyList<BarrierItem> Items, int Total);

/// <summary>One line in the history of a repair.</summary>
/// <param name="Status">Null when walkers answered that the problem is still there.</param>
/// <param name="IsChange">The plan changed but did not move on.</param>
public sealed record RepairStep(RepairStatus? Status, bool IsChange, string? Officer, string? Note, DateTimeOffset At);

public sealed record BarrierDetails(BarrierItem Barrier, bool CanDelete, bool HasPhoto, IReadOnlyList<RepairStep> Steps);

/// <summary>Reads confirmed barriers and where their repairs are.</summary>
public interface IBarrierService
{
    Task<IReadOnlyDictionary<BarrierGroup, int>> CountAsync(ConsoleArea area, CancellationToken cancellationToken = default);

    Task<BarrierList> ListAsync(
        ConsoleArea area, BarrierGroup? group, string? kindCode, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Null when there is no such barrier in an area of this officer.</summary>
    Task<BarrierDetails?> FindAsync(Guid userId, Guid reportId, CancellationToken cancellationToken = default);
}
