using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

/// <summary>What happens to a repair when walkers answer. Called by the vote rules, in the same save as the vote.</summary>
public interface IRepairOutcome
{
    /// <summary>
    /// Walkers closed the report, so the repair is finished. The caller saves. When walkers say the problem is still
    /// there, nothing needs calling: the report goes back to verified and the console shows that.
    /// </summary>
    void WalkersSayFixed(Repair repair);
}
