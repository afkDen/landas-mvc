using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>The record of what staff did. It can only be read.</summary>
[Route("admin/log")]
public class ActivityController(ICurrentUser currentUser, IActivityHistory history) : AdminController(currentUser)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? subject, string? who, int page = 1, CancellationToken cancellationToken = default)
    {
        var list = await history.ListAsync(subject, who, page, PageSize, cancellationToken);
        return View(new ActivityIndex(list.Items, subject, who, PagerPage.For(page, list.Total, PageSize)));
    }
}
