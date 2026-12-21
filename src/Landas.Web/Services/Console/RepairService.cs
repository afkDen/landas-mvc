using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

public class RepairService(ApplicationDbContext db, IAreaAccess access, IActivityLog activity, TimeProvider time) : IRepairService
{
    private static readonly ServiceResult NotFound = ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
    private static readonly ServiceResult Changed = ServiceResult.Fail(ServiceError.Conflict, "console_error_changed");

    public async Task<ServiceResult> CreateAsync(
        Guid officerId, Guid reportId, RepairForm form, CancellationToken cancellationToken = default)
    {
        var report = await db.Reports.Include(r => r.Repair).SingleOrDefaultAsync(r => r.Id == reportId, cancellationToken);
        var scope = await access.GetScopeAsync(officerId, StaffRole.Officer, cancellationToken);
        if (report?.AreaCode is null || !scope.Covers(report.AreaCode))
        {
            return NotFound;
        }

        if (report.Tier != ProblemTier.Permanent
            || RepairRules.StageOf(report.Status, report.Repair?.Status) != BarrierStage.NeedsPlan)
        {
            return Changed;
        }

        if (IsPast(form.PlannedFor))
        {
            return PastDate();
        }

        var now = time.GetUtcNow();
        var repair = new Repair { ReportId = report.Id, AreaCode = report.AreaCode, CreatedAt = now };
        ApplyPlan(repair, form, officerId, now);
        db.Repairs.Add(repair);
        Record(scope, officerId, "repair.plan", report);
        return await SaveAsync("console_plan_saved", cancellationToken);
    }

    public async Task<ServiceResult<RepairForm>> GetFormAsync(Guid officerId, Guid repairId, CancellationToken cancellationToken = default)
    {
        var (repair, _) = await FindAsync(officerId, repairId, cancellationToken);
        if (repair is null)
        {
            return ServiceResult<RepairForm>.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        return ServiceResult<RepairForm>.Ok(new RepairForm
        {
            ReportId = repair.ReportId,
            PlannedFor = repair.PlannedFor,
            Note = repair.Note,
            RowVersion = repair.RowVersion
        });
    }

    public async Task<ServiceResult> EditAsync(
        Guid officerId, Guid repairId, RepairForm form, CancellationToken cancellationToken = default)
    {
        var (repair, scope) = await FindAsync(officerId, repairId, cancellationToken);
        if (repair is null)
        {
            return NotFound;
        }

        if (!RepairRules.CanEdit(StageOf(repair)))
        {
            return Changed;
        }

        // A date that has passed may stay, but a new one has to be ahead.
        if (form.PlannedFor != repair.PlannedFor && IsPast(form.PlannedFor))
        {
            return PastDate();
        }

        ApplyPlan(repair, form, officerId, time.GetUtcNow());
        db.Entry(repair).Property(r => r.RowVersion).OriginalValue = form.RowVersion;
        Record(scope, officerId, "repair.edit", repair.Report!);
        return await SaveAsync("console_plan_saved", cancellationToken);
    }

    public async Task<ServiceResult> MarkDoneAsync(
        Guid officerId, Guid repairId, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var (repair, scope) = await FindAsync(officerId, repairId, cancellationToken);
        if (repair is null)
        {
            return NotFound;
        }

        if (!RepairRules.CanMarkDone(StageOf(repair)))
        {
            return Changed;
        }

        var now = time.GetUtcNow();
        AddStep(repair, RepairStatus.Done, officerId, note: null, now);
        db.Entry(repair).Property(r => r.RowVersion).OriginalValue = rowVersion;

        // Pending again: only answers given from now on decide if it is gone.
        repair.Report!.Status = ReportStatus.Pending;
        repair.Report.UpdatedAt = now;
        await TellReportersAsync(repair.Report, cancellationToken);
        Record(scope, officerId, "repair.done", repair.Report);
        return await SaveAsync("console_done_saved", cancellationToken);
    }

    public async Task<ServiceResult> DeleteAsync(
        Guid officerId, Guid repairId, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var (repair, scope) = await FindAsync(officerId, repairId, cancellationToken);
        if (repair is null)
        {
            return NotFound;
        }

        var wasDone = await db.RepairUpdates.AnyAsync(u => u.RepairId == repairId && u.Status == RepairStatus.Done, cancellationToken);
        if (!RepairRules.CanDelete(StageOf(repair), wasDone))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "console_error_started");
        }

        db.Entry(repair).Property(r => r.RowVersion).OriginalValue = rowVersion;
        db.Repairs.Remove(repair);
        Record(scope, officerId, "repair.delete", repair.Report!);
        return await SaveAsync("console_plan_deleted", cancellationToken);
    }

    /// <summary>The repair with its report, or null when it is missing or outside this officer's areas.</summary>
    private async Task<(Repair? Repair, AreaScope Scope)> FindAsync(Guid officerId, Guid repairId, CancellationToken cancellationToken)
    {
        var scope = await access.GetScopeAsync(officerId, StaffRole.Officer, cancellationToken);
        var repair = await db.Repairs.Include(r => r.Report).SingleOrDefaultAsync(r => r.Id == repairId, cancellationToken);
        return (repair is not null && scope.Covers(repair.AreaCode) ? repair : null, scope);
    }

    private static BarrierStage? StageOf(Repair repair) => RepairRules.StageOf(repair.Report!.Status, repair.Status);

    private void ApplyPlan(Repair repair, RepairForm form, Guid officerId, DateTimeOffset now)
    {
        repair.PlannedFor = form.PlannedFor;
        repair.Note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim();
        AddStep(repair, RepairRules.StatusFor(form.PlannedFor), officerId, repair.Note, now);
    }

    private void AddStep(Repair repair, RepairStatus status, Guid officerId, string? note, DateTimeOffset now)
    {
        repair.Status = status;
        repair.OfficerId = officerId;
        repair.UpdatedAt = now;
        db.RepairUpdates.Add(new RepairUpdate { Repair = repair, Status = status, OfficerId = officerId, Note = note, CreatedAt = now });
    }

    /// <summary>Shows "Updated" to the reporter and to people whose own report was joined to this one.</summary>
    private async Task TellReportersAsync(Report report, CancellationToken cancellationToken)
    {
        var joined = await db.Reports.Where(r => r.MergedIntoId == report.Id).ToListAsync(cancellationToken);
        foreach (var told in joined.Append(report).Where(r => r.ReporterId is not null))
        {
            told.HasUnseenUpdate = true;
        }
    }

    private void Record(AreaScope scope, Guid officerId, string action, Report report) => activity.Add(
        officerId, scope.Everywhere ? StaffRole.Admin : StaffRole.Officer, action, $"report:{report.Id}", new { report.AreaCode });

    private bool IsPast(DateOnly? date) => date < PhilippineTime.Today(time);

    private static ServiceResult PastDate() => ServiceResult.Invalid(nameof(RepairForm.PlannedFor), "console_error_past_date");

    private async Task<ServiceResult> SaveAsync(string messageKey, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(messageKey);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || SqlErrors.IsDuplicate(error))
        {
            // Another officer saved first.
            db.ChangeTracker.Clear();
            return Changed;
        }
    }
}
