using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>A walker's saved places: the list, and making, changing and removing them.</summary>
[Authorize]
[Route("saved")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SavedController(
    ISavedPlaceService places,
    IWalkingProfileService needs,
    ICurrentUser currentUser,
    IStringLocalizer text) : Controller
{
    /// <summary>Signed-out visitors see what an account keeps and a way to sign in.</summary>
    [AllowAnonymous]
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        if (currentUser.Id is not { } userId)
        {
            return View(model: (SavedPlacePage?)null);
        }

        return View(await places.ListAsync(userId, q, page, cancellationToken));
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create(string? use, CancellationToken cancellationToken)
    {
        var form = new SavedPlaceForm { UseAs = use is "home" or "work" ? use : null, SubmissionKey = Guid.NewGuid() };
        return View(await WithStationsAsync(form, cancellationToken));
    }

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(SavedPlaceForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(await WithStationsAsync(form, cancellationToken));
        }

        var result = await places.CreateAsync(currentUser.RequireId(), form.ToInput(), cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(await WithStationsAsync(form, cancellationToken));
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("details/{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var result = await places.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : NotFound();
    }

    [HttpGet("edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await places.GetAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return NotFound();
        }

        var place = result.Value;
        var form = new SavedPlaceForm
        {
            Name = place.Name, AreaName = place.AreaName, Kind = place.Kind, Latitude = place.Latitude, Longitude = place.Longitude,
            UseAs = place.Shortcut?.ToString().ToLowerInvariant(), RowVersion = place.RowVersion
        };
        return View(await WithStationsAsync(form, cancellationToken));
    }

    [HttpPost("edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, SavedPlaceForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(await WithStationsAsync(form, cancellationToken));
        }

        var result = await places.UpdateAsync(currentUser.RequireId(), id, form.ToInput(), form.RowVersion, cancellationToken);
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        if (result.Error == ServiceError.Conflict)
        {
            // Someone changed it first: show what is stored now, with the reason on top.
            TempData["Error"] = result.MessageKey;
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(await WithStationsAsync(form, cancellationToken));
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("delete/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await places.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : NotFound();
    }

    [HttpPost("delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var result = await places.DeleteAsync(currentUser.RequireId(), id, rowVersion ?? [], cancellationToken);
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        if (result.Error == ServiceError.Conflict)
        {
            TempData["Error"] = result.MessageKey;
            return RedirectToAction(nameof(Delete), new { id });
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>"Keep the places on this phone?" answered yes: adds what the phone kept to the account.</summary>
    [HttpPost("keep")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Keep(KeepCopyForm form, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireId();
        var copy = DeviceCopy.Read(ModelState.IsValid ? form.Copy : null);
        var placeCount = await places.ImportAsync(userId, copy.Places, copy.Home, copy.Work, cancellationToken);
        var needsCount = await needs.ImportAsync(userId, copy.Needs, copy.ActiveNeedsId, cancellationToken);

        TempData["Success"] = text["saved_kept", new { places = placeCount, needs = needsCount }].Value;
        return RedirectToAction(nameof(Index));
    }

    private async Task<SavedPlaceForm> WithStationsAsync(SavedPlaceForm form, CancellationToken cancellationToken)
    {
        var stations = await places.ListStationsAsync(cancellationToken);
        form.StationItems = [.. stations.Select(s => new SelectListItem($"{s.Name} ({s.LineName})", s.Slug))];
        return form;
    }
}
