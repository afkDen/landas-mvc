using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>A busy area with the closest station and the most common problem in words.</summary>
public sealed record NamedBusyArea(BusyArea Area, string? Station, ProblemKind Kind);

/// <summary>Finds the squares of an area where many people met problems.</summary>
public interface IBusyAreaService
{
    /// <summary>The first day that counts, which is the start of the month a year ago.</summary>
    DateOnly Since { get; }

    /// <param name="kindCode">Only this kind of problem, or null for all.</param>
    Task<BusyAreaResult> FindAsync(ConsoleArea area, string? kindCode, CancellationToken cancellationToken = default);

    /// <summary>Adds the words a page or a file needs: the closest station and the kind in the reader's language.</summary>
    Task<IReadOnlyList<NamedBusyArea>> NameAsync(IReadOnlyList<BusyArea> busyAreas, CancellationToken cancellationToken = default);
}
