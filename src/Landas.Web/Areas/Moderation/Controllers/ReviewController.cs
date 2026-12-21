using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Areas.Moderation.Controllers;

/// <summary>Where moderators check reports and photos before others see them.</summary>
[Area("Moderation"), Route("moderation")]
[Authorize(Roles = $"{nameof(StaffRole.Moderator)},{nameof(StaffRole.Admin)}")]
public class ReviewController(IModerationService moderation, ICurrentUser currentUser) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Reports(CancellationToken cancellationToken, int page = 1) =>
        View(await moderation.GetReportsAsync(currentUser.RequireId(), page, cancellationToken));

    [HttpGet("photos")]
    public async Task<IActionResult> Photos(CancellationToken cancellationToken, int page = 1) =>
        View(await moderation.GetPhotosAsync(currentUser.RequireId(), page, cancellationToken));

    [HttpGet("duplicates")]
    public async Task<IActionResult> Duplicates(CancellationToken cancellationToken) =>
        View(await moderation.GetPairsAsync(currentUser.RequireId(), cancellationToken));

    [HttpPost("reports/{id:guid}/approve"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> ApproveReport(Guid id, CancellationToken cancellationToken) =>
        BackTo(nameof(Reports), await moderation.ApproveReportAsync(currentUser.RequireId(), id, cancellationToken));

    /// <summary>Asks before a report is refused.</summary>
    [HttpGet("reports/{id:guid}/reject")]
    public IActionResult RejectReport(Guid id) => View(id);

    [HttpPost("reports/{id:guid}/reject"), ActionName(nameof(RejectReport)), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> RejectReportConfirmed(Guid id, CancellationToken cancellationToken) =>
        BackTo(nameof(Reports), await moderation.RejectReportAsync(currentUser.RequireId(), id, cancellationToken));

    [HttpPost("photos/{id:guid}/approve"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> ApprovePhoto(Guid id, ApprovePhotoForm form, CancellationToken cancellationToken) =>
        BackTo(nameof(Photos), ModelState.IsValid
            ? await moderation.ApprovePhotoAsync(currentUser.RequireId(), id, cancellationToken)
            : ServiceResult.Fail(ServiceError.Invalid, "report_check_confirm_error"));

    /// <summary>Asks before a picture is erased.</summary>
    [HttpGet("photos/{id:guid}/reject")]
    public IActionResult RejectPhoto(Guid id) => View(id);

    [HttpPost("photos/{id:guid}/reject"), ActionName(nameof(RejectPhoto)), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> RejectPhotoConfirmed(Guid id, CancellationToken cancellationToken) =>
        BackTo(nameof(Photos), await moderation.RejectPhotoAsync(currentUser.RequireId(), id, cancellationToken));

    [HttpPost("photos/{id:guid}/keep"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> KeepPhoto(Guid id, CancellationToken cancellationToken) =>
        BackTo(nameof(Photos), await moderation.KeepPhotoAsync(currentUser.RequireId(), id, cancellationToken));

    /// <summary>Asks before two reports become one, because that cannot be undone.</summary>
    [HttpGet("duplicates/merge")]
    public IActionResult Merge(MergeForm form) =>
        ModelState.IsValid && form.IsValidChoice ? View(form) : RedirectToAction(nameof(Duplicates));

    [HttpPost("duplicates/merge"), ActionName(nameof(Merge)), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> MergeConfirmed(MergeForm form, CancellationToken cancellationToken) =>
        BackTo(nameof(Duplicates), ModelState.IsValid && form.IsValidChoice
            ? await moderation.MergeAsync(currentUser.RequireId(), form.JoinId!.Value, form.KeepId!.Value, cancellationToken)
            : ServiceResult.Fail(ServiceError.Invalid, "console_mod_error_pair"));

    private IActionResult BackTo(string list, ServiceResult result)
    {
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction(list);
    }
}
