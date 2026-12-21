using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Reports;

/// <summary>Takes answers to "is it still there?".</summary>
public interface IReportVoteService
{
    /// <summary>
    /// Stores the answer when it counts and moves the report on. An answer that does not count leaves no row, so
    /// nobody can read from it where a person walked. Answering again replaces the earlier answer.
    /// </summary>
    Task<ServiceResult<VoteEligibility>> CastAsync(
        Guid userId, Guid reportId, VoteKind answer, double latitude, double longitude, CancellationToken cancellationToken = default);
}
