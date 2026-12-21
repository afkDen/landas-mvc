using Landas.Web.Localization;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Landas.Web.Services.Stations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Station staff say what works in a station. Admins also add, change and remove its elevators and other things.</summary>
[Authorize(Roles = $"{nameof(StaffRole.VenueManager)},{nameof(StaffRole.Admin)}")]
[Route("venues")]
public class StationsController(
    IStationService stations, IVenueService venues, ICurrentUser currentUser, IStringLocalizer text, TimeProvider time) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.RequireId();
        return View(new StationsPage(
            await stations.ListAsync(userId, q, page, cancellationToken),
            await venues.ListAsync(userId, null, 1, cancellationToken)));
    }

    [HttpGet("stations/{slug}")]
    public async Task<IActionResult> Details(string slug, CancellationToken cancellationToken)
    {
        var result = await stations.GetAsync(currentUser.RequireId(), slug, cancellationToken);
        return result.Succeeded ? View(result.Value) : this.ToErrorPage(result);
    }

    /// <summary>The news about one thing: working, not working, or closed for repairs between two days.</summary>
    [HttpGet("facilities/status/{id:guid}")]
    public async Task<IActionResult> Status(Guid id, CancellationToken cancellationToken)
    {
        var result = await stations.GetFacilityAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToErrorPage(result);
        }

        var facility = result.Value.Facility;
        var repairsAhead = facility.PlannedUntil > time.GetUtcNow();
        return View(new FacilityNewsForm
        {
            Page = result.Value,
            RepairsFrom = repairsAhead && facility.PlannedFrom is { } first ? PhilippineTime.DayOf(first) : null,
            RepairsUntil = repairsAhead && facility.PlannedUntil is { } last ? PhilippineTime.DayOf(last) : null,
            RowVersion = facility.RowVersion
        });
    }

    [HttpPost("facilities/status/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Status(Guid id, FacilityNewsForm form, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireId();
        var found = await stations.GetFacilityAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return this.ToErrorPage(found);
        }

        form.Page = found.Value;
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await stations.UpdateStatusAsync(userId, id, form.ToNews(), form.RowVersion, cancellationToken);
        if (result.Error == ServiceError.Invalid)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        return AfterSave(result, found.Value.StationSlug, nameof(Status), id);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpGet("stations/{slug}/add")]
    public async Task<IActionResult> Create(string slug, CancellationToken cancellationToken)
    {
        var station = await stations.GetAsync(currentUser.RequireId(), slug, cancellationToken);
        return station.Succeeded
            ? View(ForStation(new FacilityForm(), station.Value.Name, slug))
            : this.ToErrorPage(station);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpPost("stations/{slug}/add")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(string slug, FacilityForm form, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireId();
        var station = await stations.GetAsync(userId, slug, cancellationToken);
        if (!station.Succeeded)
        {
            return this.ToErrorPage(station);
        }

        if (!ModelState.IsValid)
        {
            return View(ForStation(form, station.Value.Name, slug));
        }

        var result = await stations.AddFacilityAsync(userId, slug, form.Kind!.Value, form.Label, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction(nameof(Details), new { slug });
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpGet("facilities/edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await stations.GetFacilityAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToErrorPage(result);
        }

        var facility = result.Value.Facility;
        var form = new FacilityForm { Kind = facility.Kind, Label = facility.Label, RowVersion = facility.RowVersion };
        return View(ForStation(form, result.Value.StationName, result.Value.StationSlug));
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpPost("facilities/edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, FacilityForm form, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireId();
        var found = await stations.GetFacilityAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return this.ToErrorPage(found);
        }

        if (!ModelState.IsValid)
        {
            return View(ForStation(form, found.Value.StationName, found.Value.StationSlug));
        }

        var result = await stations.EditFacilityAsync(userId, id, form.Kind!.Value, form.Label, form.RowVersion, cancellationToken);
        return AfterSave(result, found.Value.StationSlug, nameof(Edit), id);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpGet("facilities/delete/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await stations.GetFacilityAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : this.ToErrorPage(result);
    }

    [Authorize(Roles = nameof(StaffRole.Admin))]
    [HttpPost("facilities/delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireId();
        var found = await stations.GetFacilityAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return this.ToErrorPage(found);
        }

        var result = await stations.DeleteFacilityAsync(userId, id, rowVersion ?? [], cancellationToken);
        return AfterSave(result, found.Value.StationSlug, nameof(Delete), id);
    }

    /// <summary>Back to the station after a success. When someone else changed the row first, shows what is stored now.</summary>
    private IActionResult AfterSave(ServiceResult result, string slug, string retryAction, Guid id)
    {
        if (result.Error is ServiceError.NotFound or ServiceError.Forbidden)
        {
            return this.ToErrorPage(result);
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return result.Succeeded ? RedirectToAction(nameof(Details), new { slug }) : RedirectToAction(retryAction, new { id });
    }

    private FacilityForm ForStation(FacilityForm form, string stationName, string slug)
    {
        form.StationName = stationName;
        form.StationSlug = slug;
        form.Kinds = Enum.GetValues<FacilityKind>()
            .Select(kind => new SelectListItem(text[FacilityWords.KindKey(kind)], kind.ToString()));
        return form;
    }
}
