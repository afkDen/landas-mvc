using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;

namespace Landas.Web.Services.Admin;

public sealed record ProblemKindDetails(ProblemKind Kind, int Reports);

/// <summary>
/// The kinds of problem walkers can report. A kind that a report uses is switched off instead of deleted, so old reports
/// keep their words.
/// </summary>
public interface IProblemKindService
{
    /// <summary>Every kind in the order walkers see them, also the ones that are switched off.</summary>
    Task<IReadOnlyList<ProblemKind>> ListAsync(CancellationToken cancellationToken = default);

    Task<ProblemKindDetails?> FindAsync(string code, CancellationToken cancellationToken = default);
    Task<ProblemKindForm?> GetFormAsync(string code, CancellationToken cancellationToken = default);
    Task<ServiceResult> CreateAsync(Guid adminId, ProblemKindForm form, CancellationToken cancellationToken = default);
    Task<ServiceResult> EditAsync(Guid adminId, string code, ProblemKindForm form, CancellationToken cancellationToken = default);

    /// <summary>Deletes a kind no report uses. A kind in use is switched off, and the message says so.</summary>
    Task<ServiceResult> RemoveAsync(Guid adminId, string code, byte[] rowVersion, CancellationToken cancellationToken = default);
}
