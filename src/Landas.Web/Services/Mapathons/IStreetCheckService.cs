namespace Landas.Web.Services.Mapathons;

/// <summary>Street checks: answers about one street, and a moderator's choice when two people disagree.</summary>
public interface IStreetCheckService
{
    /// <summary>The street to check, or null when there is none. <c>userId</c> is null for a signed-out visitor.</summary>
    Task<StreetToCheck?> GetStreetAsync(Guid taskId, Guid? userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores one person's answers. The same person can check a street once, two people finish it, and a mapathon that
    /// ended takes no more answers. Sending the same <paramref name="submissionKey"/> again changes nothing.
    /// </summary>
    Task<ServiceResult> SubmitAsync(
        Guid userId, Guid taskId, Guid submissionKey, IReadOnlyDictionary<string, string> answers, CancellationToken cancellationToken = default);

    /// <summary>What this person answered about the street, or null.</summary>
    Task<IReadOnlyDictionary<string, string>?> GetMyAnswersAsync(Guid taskId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Streets where two people differ, in the areas this moderator looks after.</summary>
    Task<PagedList<DisputedStreet>> ListDisputedAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default);

    /// <summary>One street to settle. A moderator of another area is refused.</summary>
    Task<ServiceResult<DisputedStreet>> GetDisputedAsync(Guid moderatorId, Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>Records the moderator's choice for every question that differs and closes the street.</summary>
    Task<ServiceResult> SettleAsync(
        Guid moderatorId, Guid taskId, IReadOnlyDictionary<string, string> picks, CancellationToken cancellationToken = default);
}
