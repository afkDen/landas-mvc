using Landas.Web.Models.ViewModels;

namespace Landas.Web.Services.Console;

/// <summary>
/// A city office's repair plans. Officers act only inside their areas; for anyone else a barrier or a plan does not
/// exist. Every change adds a line to the repair's history and to the activity log.
/// </summary>
public interface IRepairService
{
    /// <summary>Plans a repair for a confirmed barrier that has none.</summary>
    Task<ServiceResult> CreateAsync(Guid officerId, Guid reportId, RepairForm form, CancellationToken cancellationToken = default);

    /// <summary>The form filled with the plan as it is now.</summary>
    Task<ServiceResult<RepairForm>> GetFormAsync(Guid officerId, Guid repairId, CancellationToken cancellationToken = default);

    Task<ServiceResult> EditAsync(Guid officerId, Guid repairId, RepairForm form, CancellationToken cancellationToken = default);

    /// <summary>Says the work is done and asks walkers. The barrier counts as fixed only after they confirm it.</summary>
    Task<ServiceResult> MarkDoneAsync(Guid officerId, Guid repairId, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Removes a plan whose work has not started. The barrier needs a plan again.</summary>
    Task<ServiceResult> DeleteAsync(Guid officerId, Guid repairId, byte[] rowVersion, CancellationToken cancellationToken = default);
}
