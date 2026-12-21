using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Console;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Areas.Console.Controllers;

/// <summary>Evidence files: a table for a spreadsheet and a page to print or save as PDF.</summary>
[Route("console/evidence")]
public class EvidenceController(
    IConsoleAreas areas,
    ICurrentUser currentUser,
    IEvidenceService evidence,
    IStringLocalizer text) : ConsoleController(areas, currentUser)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? place, CancellationToken cancellationToken)
    {
        var (head, stop) = await OpenAreaAsync(place, "console_exports_title", "console_exports_intro", cancellationToken);
        return stop ?? View(head);
    }

    /// <summary>A POST, because each file is counted and written to the activity log.</summary>
    [HttpPost("csv")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Csv(string place, CancellationToken cancellationToken)
    {
        var (open, started) = await StartAsync(place, EvidenceFormat.Csv, cancellationToken);
        if (!started.Succeeded)
        {
            return Refuse(started, place);
        }

        var facts = await evidence.ReadAsync(OfficerId, open!, started.Value, cancellationToken);
        var name = $"landas-evidence-{open!.Code}-{PhilippineTime.DayOf(facts!.MadeAt):yyyy-MM-dd}-{facts.FileNumber}.csv";
        return File(EvidenceCsv.Write(facts, text), "text/csv; charset=utf-8", name);
    }

    [HttpPost("print")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> StartPrint(string place, CancellationToken cancellationToken)
    {
        var (_, started) = await StartAsync(place, EvidenceFormat.Print, cancellationToken);
        return started.Succeeded
            ? RedirectToAction(nameof(Print), new { code = place, number = started.Value })
            : Refuse(started, place);
    }

    [HttpGet("print/{code}/{number}")]
    public async Task<IActionResult> Print(string code, string number, CancellationToken cancellationToken)
    {
        var (head, stop) = await OpenAreaAsync(code, "console_exports_title", "console_exports_intro", cancellationToken);
        if (stop is not null)
        {
            return stop;
        }

        var facts = await evidence.ReadAsync(OfficerId, head.Area!, number, cancellationToken);
        return facts is null ? NotFound() : View(facts);
    }

    private async Task<(ConsoleArea? Area, ServiceResult<string> Started)> StartAsync(
        string code, EvidenceFormat format, CancellationToken cancellationToken)
    {
        var area = await FindAreaAsync(code, cancellationToken);
        return area is null
            ? (null, ServiceResult<string>.Fail(ServiceError.NotFound, "app_error_not_found_api"))
            : (area, await evidence.StartAsync(OfficerId, area, format, cancellationToken));
    }

    private IActionResult Refuse(ServiceResult result, string place)
    {
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData["Error"] = result.MessageKey;
        return LocalRedirect($"~/console/evidence?place={Uri.EscapeDataString(place)}");
    }
}
