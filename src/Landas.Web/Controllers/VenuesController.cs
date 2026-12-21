using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Landas.Web.Services.Stations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Buildings: opening hours and the entrance without steps. Stations are in <see cref="StationsController"/>.</summary>
[Authorize(Roles = $"{nameof(StaffRole.VenueManager)},{nameof(StaffRole.Admin)}")]
[Route("venues/buildings")]
public class VenuesController(IVenueService venues, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        ViewData["CanAdd"] = await venues.CanAddAsync(currentUser.RequireId(), cancellationToken);
        return View(await venues.ListAsync(currentUser.RequireId(), q, page, cancellationToken));
    }

    [HttpGet("details/{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var result = await venues.GetAsync(currentUser.RequireId(), id, cancellationToken);
        ViewData["CanDelete"] = currentUser.IsInRole(StaffRole.Admin);
        return result.Succeeded ? View(result.Value) : this.ToErrorPage(result);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpGet("create")]
    public IActionResult Create() => View(new VenueForm { CanChangeOsmRef = true });

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(VenueForm form, CancellationToken cancellationToken)
    {
        form.CanChangeOsmRef = true;
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await venues.CreateAsync(currentUser.RequireId(), form.ToInput(), cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpGet("edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await venues.GetAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToErrorPage(result);
        }

        var venue = result.Value;
        return View(new VenueForm
        {
            Name = venue.Name, OsmRef = venue.OsmRef, Hours = venue.Hours, Latitude = venue.Latitude, Longitude = venue.Longitude,
            RowVersion = venue.RowVersion, CanChangeOsmRef = currentUser.IsInRole(StaffRole.Admin)
        });
    }

    [HttpPost("edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, VenueForm form, CancellationToken cancellationToken)
    {
        form.CanChangeOsmRef = currentUser.IsInRole(StaffRole.Admin);
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await venues.UpdateAsync(currentUser.RequireId(), id, form.ToInput(), form.RowVersion, cancellationToken);
        if (result.Error == ServiceError.Invalid)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        return AfterSave(result, id, nameof(Edit), RedirectToAction(nameof(Details), new { id }));
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpGet("delete/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await venues.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : this.ToErrorPage(result);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpPost("delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var result = await venues.DeleteAsync(currentUser.RequireId(), id, rowVersion ?? [], cancellationToken);
        return AfterSave(result, id, nameof(Delete), RedirectToAction(nameof(Index)));
    }

    /// <summary>Goes on after a success. When someone else changed the row first, shows what is stored now.</summary>
    private IActionResult AfterSave(ServiceResult result, Guid id, string retryAction, IActionResult next)
    {
        if (result.Error is ServiceError.NotFound or ServiceError.Forbidden)
        {
            return this.ToErrorPage(result);
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return result.Succeeded ? next : RedirectToAction(retryAction, new { id });
    }
}
