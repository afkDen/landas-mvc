using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>A walker's needs: the ready-made sets, their own sets, and which one the map plans with.</summary>
[Authorize]
[Route("needs")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class NeedsController(IWalkingProfileService needs, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    /// <summary>
    /// Without an account a ready-made set can be used too: the page keeps the choice on the phone. <c>?back=</c> is the
    /// map screen that asked, and choosing a set returns there.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("")]
    public async Task<IActionResult> Index(string? back, CancellationToken cancellationToken)
    {
        back = Url.IsLocalUrl(back) ? back : null;
        if (currentUser.Id is not { } userId)
        {
            var standard = WalkingStandards.For(WalkingBase.Standard);
            return View(new NeedsPage(false, WalkingBase.Standard, null, [], LimitWords.Lines(WalkingBase.Standard, standard.Limits, text), MissingDataChoice.Optimistic, back));
        }

        var overview = await needs.GetOverviewAsync(userId, cancellationToken);
        var limits = overview.Active?.Limits ?? WalkingStandards.For(overview.Base).Limits;
        var shownBase = overview.Active?.Base ?? overview.Base;
        return View(new NeedsPage(
            true, overview.Base, overview.Active, overview.Own, LimitWords.Lines(shownBase, limits, text),
            overview.Active?.MissingData ?? MissingDataChoice.Optimistic, back));
    }

    /// <summary>One of the ready-made sets becomes the one in use.</summary>
    [HttpPost("ready/{walkingBase}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> UseReadyMade(WalkingBase walkingBase, string? back, CancellationToken cancellationToken)
    {
        var result = await needs.UseReadyMadeAsync(currentUser.RequireId(), walkingBase, cancellationToken);
        if (result.Succeeded && Url.IsLocalUrl(back))
        {
            return LocalRedirect(back);
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "needs_in_use" : result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("use/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Use(Guid id, CancellationToken cancellationToken)
    {
        var result = await needs.UseAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return NotFound();
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>A new set starts from a ready-made one (<c>?from=Wheelchair</c>), Standard when none is named.</summary>
    [HttpGet("create")]
    public IActionResult Create(WalkingBase from) =>
        View(WalkingProfileForm.StartingFrom(WalkingStandards.All.Contains(from) ? from : WalkingBase.Standard));

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(WalkingProfileForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await needs.CreateAsync(currentUser.RequireId(), form.ToInput(), cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("details/{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var result = await needs.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded
            ? View(new NeedsDetails(result.Value, LimitWords.Lines(result.Value.Base, result.Value.Limits, text)))
            : NotFound();
    }

    [HttpGet("edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await needs.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(WalkingProfileForm.FromItem(result.Value)) : NotFound();
    }

    [HttpPost("edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, WalkingProfileForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await needs.UpdateAsync(currentUser.RequireId(), id, form.ToInput(), form.RowVersion, cancellationToken);
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        if (result.Error == ServiceError.Conflict)
        {
            TempData["Error"] = result.MessageKey;
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("delete/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await needs.GetAsync(currentUser.RequireId(), id, cancellationToken);
        return result.Succeeded ? View(result.Value) : NotFound();
    }

    [HttpPost("delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var result = await needs.DeleteAsync(currentUser.RequireId(), id, rowVersion ?? [], cancellationToken);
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
}
