using Landas.Web.Controllers;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>The list of cities and other areas staff can work in.</summary>
[Route("admin/areas")]
public class AreasController(ICurrentUser currentUser, IAreaService areas, IStringLocalizer text) : AdminController(currentUser)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? search, AreaLevel? level, int page = 1, CancellationToken cancellationToken = default)
    {
        var list = await areas.ListAsync(search, level, page, PageSize, cancellationToken);
        return View(new AreaIndex(list.Items, search, level, PagerPage.For(page, list.Total, PageSize)));
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> Details(string code, CancellationToken cancellationToken)
    {
        var details = await areas.FindAsync(code, cancellationToken);
        return details is null ? NotFound() : View(details);
    }

    [HttpGet("create")]
    public Task<IActionResult> Create(CancellationToken cancellationToken) => ShowFormAsync(new AreaForm(), cancellationToken);

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(AreaForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ShowFormAsync(form, cancellationToken);
        }

        var result = await areas.CreateAsync(AdminId, form, cancellationToken);
        return await SavedOrShowAsync(result, form, form.Code, cancellationToken);
    }

    [HttpGet("{code}/edit")]
    public async Task<IActionResult> Edit(string code, CancellationToken cancellationToken)
    {
        var form = await areas.GetFormAsync(code, cancellationToken);
        return form is null ? NotFound() : await ShowFormAsync(form, cancellationToken);
    }

    [HttpPost("{code}/edit")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(string code, AreaForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ShowFormAsync(form, cancellationToken);
        }

        var result = await areas.EditAsync(AdminId, code, form, cancellationToken);
        return await SavedOrShowAsync(result, form, code, cancellationToken);
    }

    [HttpGet("{code}/delete")]
    public async Task<IActionResult> Delete(string code, CancellationToken cancellationToken)
    {
        var form = await areas.GetFormAsync(code, cancellationToken);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost("{code}/delete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(string code, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var result = await areas.DeleteAsync(AdminId, code, rowVersion, cancellationToken);
        return result.Succeeded ? Finish(result, nameof(Index)) : Finish(result, nameof(Details), new { code });
    }

    /// <summary>A mistake in a field shows the form again. Anything else goes to the area's page with a message.</summary>
    private async Task<IActionResult> SavedOrShowAsync(
        ServiceResult result, AreaForm form, string code, CancellationToken cancellationToken)
    {
        if (result.FieldErrors.Count == 0)
        {
            return Finish(result, nameof(Details), new { code });
        }

        ModelState.AddErrors(result, text);
        return await ShowFormAsync(form, cancellationToken);
    }

    private async Task<IActionResult> ShowFormAsync(AreaForm form, CancellationToken cancellationToken)
    {
        ViewData["AreaNames"] = await areas.ListNamesAsync(cancellationToken);
        return View(form);
    }
}
