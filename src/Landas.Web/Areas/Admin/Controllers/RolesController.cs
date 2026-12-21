using Landas.Web.Controllers;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>Who has which staff role, and in which area.</summary>
public class RolesController(
    ICurrentUser currentUser,
    IStaffService staff,
    IRoleGrantService grants,
    IAreaService areas,
    IStringLocalizer text) : AdminController(currentUser)
{
    [HttpGet("admin")]
    [HttpGet("admin/roles")]
    public async Task<IActionResult> Index(string? search, StaffRole? role, int page = 1, CancellationToken cancellationToken = default)
    {
        var list = await staff.ListAsync(search, role, page, PageSize, cancellationToken);
        return View(new RoleIndex(list.Items, search, role, PagerPage.For(page, list.Total, PageSize)));
    }

    [HttpGet("admin/roles/give")]
    public Task<IActionResult> Give(CancellationToken cancellationToken) => ShowFormAsync(new GiveRoleForm(), cancellationToken);

    [HttpPost("admin/roles/give")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Give(GiveRoleForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ShowFormAsync(form, cancellationToken);
        }

        var result = await staff.GiveAsync(AdminId, form.UserName, form.Role!.Value, form.Area, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return await ShowFormAsync(form, cancellationToken);
        }

        TempData["Success"] = "console_roles_given";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("admin/roles/{id:guid}/remove")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        var grant = await staff.FindAsync(id, cancellationToken);
        return grant is null ? NotFound() : View(grant);
    }

    [HttpPost("admin/roles/{id:guid}/remove")]
    [ActionName(nameof(Remove))]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> RemoveConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var result = await grants.RevokeAsync(AdminId, id, cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = "console_roles_removed";
            return RedirectToAction(nameof(Index));
        }

        return Finish(result, nameof(Index));
    }

    private async Task<IActionResult> ShowFormAsync(GiveRoleForm form, CancellationToken cancellationToken)
    {
        ViewData["AreaNames"] = await areas.ListNamesAsync(cancellationToken);
        return View(form);
    }
}
