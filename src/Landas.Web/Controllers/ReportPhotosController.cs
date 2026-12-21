using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Controllers;

/// <summary>Sends report photos and takes flags about them.</summary>
[Route("reports/photos/{id:guid}")]
public class ReportPhotosController(IReportPhotoService photos, ICurrentUser currentUser) : Controller
{
    [HttpGet(""), EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Show(Guid id, CancellationToken cancellationToken)
    {
        var photo = await photos.GetAsync(id, currentUser.Id, cancellationToken);
        if (photo is null)
        {
            return NotFound();
        }

        // Browsers ask again each time, because a photo can be hidden at any moment. A photo still being checked must
        // not stay in any cache.
        Response.Headers.CacheControl = photo.IsPublic ? "no-cache" : "no-store";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'";
        Response.Headers.ContentDisposition = "inline";
        Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        return File(photo.Content, photo.ContentType);
    }

    [Authorize, HttpPost("flag"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Flag(Guid id, Guid reportId, PhotoFlagReason? reason, CancellationToken cancellationToken)
    {
        if (reason is { } chosen && Enum.IsDefined(chosen))
        {
            var result = await photos.FlagAsync(currentUser.RequireId(), id, chosen, cancellationToken);
            TempData["Success"] = result.MessageKey;
        }
        else
        {
            TempData["Error"] = "report_flag_question";
        }

        return RedirectToAction(nameof(ReportsController.Details), "Reports", new { id = reportId });
    }
}
