using Landas.Web.Controllers;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>The kinds of problem walkers can report.</summary>
[Route("admin/kinds")]
public class KindsController(ICurrentUser currentUser, IProblemKindService kinds, IStringLocalizer text) : AdminController(currentUser)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) => View(await kinds.ListAsync(cancellationToken));

    [HttpGet("{code}")]
    public async Task<IActionResult> Details(string code, CancellationToken cancellationToken)
    {
        var details = await kinds.FindAsync(code, cancellationToken);
        return details is null ? NotFound() : View(details);
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var all = await kinds.ListAsync(cancellationToken);
        return View(new ProblemKindForm { SortOrder = all.Select(k => k.SortOrder).DefaultIfEmpty().Max() + 1 });
    }

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Create(ProblemKindForm form, CancellationToken cancellationToken) =>
        ModelState.IsValid
            ? SavedOrShow(await kinds.CreateAsync(AdminId, form, cancellationToken), form, form.Code)
            : View(form);

    [HttpGet("{code}/edit")]
    public async Task<IActionResult> Edit(string code, CancellationToken cancellationToken)
    {
        var form = await kinds.GetFormAsync(code, cancellationToken);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost("{code}/edit")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(string code, ProblemKindForm form, CancellationToken cancellationToken) =>
        ModelState.IsValid
            ? SavedOrShow(await kinds.EditAsync(AdminId, code, form, cancellationToken), form, code)
            : View(form);

    [HttpGet("{code}/delete")]
    public async Task<IActionResult> Delete(string code, CancellationToken cancellationToken)
    {
        var details = await kinds.FindAsync(code, cancellationToken);
        return details is null ? NotFound() : View(details);
    }

    [HttpPost("{code}/delete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(string code, byte[] rowVersion, CancellationToken cancellationToken) =>
        Finish(await kinds.RemoveAsync(AdminId, code, rowVersion, cancellationToken), nameof(Index));

    /// <summary>A mistake in a field shows the form again. Anything else goes to the kind's page with a message.</summary>
    private IActionResult SavedOrShow(ServiceResult result, ProblemKindForm form, string code)
    {
        if (result.FieldErrors.Count == 0)
        {
            return Finish(result, nameof(Details), new { code });
        }

        ModelState.AddErrors(result, text);
        return View(form);
    }
}
