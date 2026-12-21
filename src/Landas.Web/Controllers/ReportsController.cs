using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Problems on the street: the list, one report, and a person's own reports.</summary>
[Route("reports/[action]")]
public class ReportsController(
    IReportService reports, IReportVoteService votes, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    /// <summary>One photo and a few short fields.</summary>
    private const long MaxFormBytes = PhotoCleaner.MaxUploadBytes + 1024 * 1024;

    [HttpGet("/reports"), EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Index(ReportFilter filter, CancellationToken cancellationToken) =>
        View(await reports.GetListAsync(filter, cancellationToken));

    [HttpGet("{id:guid}"), EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.GetDetailsAsync(id, currentUser.Id, cancellationToken);
        if (report is null)
        {
            return NotFound();
        }

        return report.MovedToId is { } movedTo ? RedirectToAction(nameof(Details), new { id = movedTo }) : View(report);
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken, int page = 1) =>
        View(await reports.GetMineAsync(currentUser.RequireId(), page, cancellationToken));

    [Authorize, HttpGet]
    public async Task<IActionResult> Create(string? kind, double? latitude, double? longitude, CancellationToken cancellationToken) =>
        View(new ReportForm
        {
            KindCode = kind ?? "",
            Latitude = latitude,
            Longitude = longitude,
            SubmissionKey = Guid.NewGuid(),
            Kinds = await reports.GetKindsAsync(cancellationToken)
        });

    [Authorize, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    [RequestSizeLimit(MaxFormBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxFormBytes)]
    public async Task<IActionResult> Create(ReportForm form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await reports.CreateAsync(currentUser.RequireId(), form, cancellationToken);
            if (result.Succeeded)
            {
                TempData["Success"] = result.Value switch
                {
                    { HasJoined: true } => "report_state_joined",
                    { IsHeld: true } => "report_sent_held_message",
                    _ => "report_sent_message"
                };
                return RedirectToAction(nameof(Details), new { id = result.Value.ShownId });
            }

            ShowErrors(result);
        }

        form.Kinds = await reports.GetKindsAsync(cancellationToken);
        return View(form);
    }

    [Authorize, HttpGet("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await reports.GetForEditAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : BackToReport(id, result);
    }

    [Authorize, HttpPost("{id:guid}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    [RequestSizeLimit(MaxFormBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxFormBytes)]
    public async Task<IActionResult> Edit(Guid id, ReportForm form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await reports.UpdateAsync(currentUser.RequireId(), id, form, cancellationToken);
            if (result.Succeeded || result.Error != ServiceError.Invalid)
            {
                return BackToReport(id, result);
            }

            ShowErrors(result);
        }

        var saved = await reports.GetForEditAsync(currentUser.RequireId(), id, cancellationToken);
        if (!saved.Succeeded)
        {
            return BackToReport(id, saved);
        }

        (form.Kinds, form.PhotoId) = (saved.Value.Kinds, saved.Value.PhotoId);
        return View(form);
    }

    [Authorize, HttpGet("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await reports.GetForDeleteAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : BackToReport(id, result);
    }

    [Authorize, HttpPost("{id:guid}"), ActionName(nameof(Delete)), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> DeleteConfirmed(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var result = await reports.DeleteAsync(currentUser.RequireId(), id, rowVersion, cancellationToken);
        if (!result.Succeeded)
        {
            return BackToReport(id, result);
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Mine));
    }

    /// <summary>"Is it still there?". The browser adds where the person stands.</summary>
    [Authorize, HttpPost("{id:guid}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Answer(Guid id, ReportAnswerForm form, CancellationToken cancellationToken)
    {
        if (form is not { Answer: { } answer, Latitude: { } latitude, Longitude: { } longitude })
        {
            TempData["Error"] = "report_view_no_location";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await votes.CastAsync(currentUser.RequireId(), id, answer, latitude, longitude, cancellationToken);
        if (!result.Succeeded)
        {
            return NotFound();
        }

        var (tone, message) = result.Value switch
        {
            VoteEligibility.TooFar => ("Info", "report_view_far"),
            VoteEligibility.OwnReport => ("Info", "report_view_yours"),
            VoteEligibility.Closed => ("Info", "report_answer_closed"),
            _ => ("Success", "report_ask_thanks")
        };
        TempData[tone] = message;
        return RedirectToAction(nameof(Details), new { id });
    }

    private void ShowErrors(ServiceResult result)
    {
        foreach (var (field, key) in result.FieldErrors)
        {
            ModelState.AddModelError(field, text[key]);
        }

        if (result.FieldErrors.Count == 0)
        {
            ModelState.AddModelError("", text[result.MessageKey!]);
        }
    }

    private IActionResult BackToReport(Guid id, ServiceResult result)
    {
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction(nameof(Details), new { id });
    }
}
