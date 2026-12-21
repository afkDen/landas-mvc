using Landas.Web.Controllers;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Console;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Areas.Console.Controllers;

/// <summary>Planning a repair, changing the plan, saying the work is done, and deleting a plan.</summary>
[Route("console/repairs")]
public class RepairsController(
    IConsoleAreas areas,
    ICurrentUser currentUser,
    IBarrierService barriers,
    IRepairService repairs,
    IStringLocalizer text) : ConsoleController(areas, currentUser)
{
    [HttpGet("create/{reportId:guid}")]
    public async Task<IActionResult> Create(Guid reportId, CancellationToken cancellationToken) =>
        await ShowFormAsync(new RepairForm(), reportId, cancellationToken);

    [HttpPost("create/{reportId:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(Guid reportId, RepairForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ShowFormAsync(form, reportId, cancellationToken);
        }

        var result = await repairs.CreateAsync(OfficerId, reportId, form, cancellationToken);
        return result.FieldErrors.Count > 0
            ? await ShowErrorsAsync(result, form, reportId, cancellationToken)
            : BackToBarrier(result, reportId);
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var form = await repairs.GetFormAsync(OfficerId, id, cancellationToken);
        return form.Succeeded ? await ShowFormAsync(form.Value, form.Value.ReportId, cancellationToken) : NotFound();
    }

    [HttpPost("{id:guid}/edit")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, RepairForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ShowFormAsync(form, form.ReportId, cancellationToken);
        }

        var result = await repairs.EditAsync(OfficerId, id, form, cancellationToken);
        return result.FieldErrors.Count > 0
            ? await ShowErrorsAsync(result, form, form.ReportId, cancellationToken)
            : BackToBarrier(result, form.ReportId);
    }

    [HttpGet("{id:guid}/done")]
    public Task<IActionResult> Done(Guid id, CancellationToken cancellationToken) => AskAsync(id, cancellationToken);

    [HttpPost("{id:guid}/done")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Done(Guid id, Guid reportId, byte[] rowVersion, CancellationToken cancellationToken) =>
        BackToBarrier(await repairs.MarkDoneAsync(OfficerId, id, rowVersion, cancellationToken), reportId);

    [HttpGet("{id:guid}/delete")]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) => AskAsync(id, cancellationToken);

    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, Guid reportId, byte[] rowVersion, CancellationToken cancellationToken) =>
        BackToBarrier(await repairs.DeleteAsync(OfficerId, id, rowVersion, cancellationToken), reportId);

    private async Task<IActionResult> ShowFormAsync(RepairForm form, Guid reportId, CancellationToken cancellationToken)
    {
        var details = await barriers.FindAsync(OfficerId, reportId, cancellationToken);
        if (details is null)
        {
            return NotFound();
        }

        ViewData["Barrier"] = details.Barrier;
        return View(form);
    }

    private Task<IActionResult> ShowErrorsAsync(
        ServiceResult result, RepairForm form, Guid reportId, CancellationToken cancellationToken)
    {
        ModelState.AddErrors(result, text);
        return ShowFormAsync(form, reportId, cancellationToken);
    }

    /// <summary>A page with one question about a repair.</summary>
    private async Task<IActionResult> AskAsync(Guid repairId, CancellationToken cancellationToken)
    {
        var form = await repairs.GetFormAsync(OfficerId, repairId, cancellationToken);
        var details = form.Succeeded ? await barriers.FindAsync(OfficerId, form.Value.ReportId, cancellationToken) : null;
        return details is null ? NotFound() : View(new RepairQuestion(details.Barrier, repairId, form.Value.RowVersion));
    }

    /// <summary>Every change ends on the barrier's page, with what happened in one message.</summary>
    private IActionResult BackToBarrier(ServiceResult result, Guid reportId)
    {
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction("Details", "Barriers", new { id = reportId });
    }
}
