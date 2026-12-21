using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Where a moderator decides street answers that two people gave differently.</summary>
[Authorize(Roles = $"{nameof(StaffRole.Moderator)},{nameof(StaffRole.Admin)}")]
[Route("mapathons/settle")]
public class SettleController(IStreetCheckService checks, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(await checks.ListDisputedAsync(currentUser.RequireId(), page, cancellationToken));

    [HttpGet("{taskId:guid}")]
    public async Task<IActionResult> Decide(Guid taskId, CancellationToken cancellationToken)
    {
        var street = await checks.GetDisputedAsync(currentUser.RequireId(), taskId, cancellationToken);
        if (street.Error == ServiceError.Conflict)
        {
            // Another moderator was faster.
            TempData["Info"] = street.MessageKey;
            return RedirectToAction(nameof(Index));
        }

        return street.Succeeded ? View(street.Value) : this.ToErrorPage(street);
    }

    [HttpPost("{taskId:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Decide(Guid taskId, SettleForm form, CancellationToken cancellationToken)
    {
        var moderatorId = currentUser.RequireId();
        var result = await checks.SettleAsync(moderatorId, taskId, form.Picks, cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = result.MessageKey;
            return RedirectToAction(nameof(Index));
        }

        if (result.Error is ServiceError.NotFound or ServiceError.Forbidden)
        {
            return this.ToErrorPage(result);
        }

        // Already decided by someone else, or an answer is missing: say so and show the street again.
        var street = await checks.GetDisputedAsync(moderatorId, taskId, cancellationToken);
        if (!street.Succeeded)
        {
            TempData["Error"] = result.MessageKey;
            return RedirectToAction(nameof(Index));
        }

        ModelState.AddModelError("", text[result.MessageKey!]);
        return View(street.Value);
    }
}
