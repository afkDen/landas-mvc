namespace Landas.Web.Services.Console;

/// <summary>Everything an evidence file says. It has no field for a reporter, a vote or an exact time.</summary>
public sealed record Evidence(
    ConsoleArea Area,
    string FileNumber,
    DateTimeOffset MadeAt,
    DateOnly Since,
    IReadOnlyList<BarrierItem> Barriers,
    IReadOnlyList<NamedBusyArea> BusyAreas,
    int Hidden);

public enum EvidenceFormat
{
    Csv,
    Print
}

/// <summary>
/// Makes the evidence files a city office attaches to a request. Each file has a number in the activity log, and one
/// person can make <see cref="PerDay"/> in a day.
/// </summary>
public interface IEvidenceService
{
    const int PerDay = 10;

    /// <summary>Counts and records a new file and returns its number.</summary>
    Task<ServiceResult<string>> StartAsync(
        Guid officerId, ConsoleArea area, EvidenceFormat format, CancellationToken cancellationToken = default);

    /// <summary>The facts for a file this person started for this area, or null.</summary>
    Task<Evidence?> ReadAsync(Guid officerId, ConsoleArea area, string fileNumber, CancellationToken cancellationToken = default);
}
