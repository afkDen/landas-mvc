using Landas.Web.Data;
using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Console;

public class RepairOutcome(ApplicationDbContext db, TimeProvider time) : IRepairOutcome
{
    public void WalkersSayFixed(Repair repair)
    {
        if (repair.Status == RepairStatus.Resolved)
        {
            return;
        }

        var now = time.GetUtcNow();
        repair.Status = RepairStatus.Resolved;
        repair.UpdatedAt = now;
        db.RepairUpdates.Add(new RepairUpdate { RepairId = repair.Id, Status = RepairStatus.Resolved, CreatedAt = now });
    }
}
