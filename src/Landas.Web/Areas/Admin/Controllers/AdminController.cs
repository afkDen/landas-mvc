using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Areas.Admin.Controllers;

/// <summary>What every admin page shares: only admins may open it.</summary>
[Area("Admin")]
[Authorize(Roles = nameof(StaffRole.Admin))]
[TypeFilter<AdminsNowFilter>]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class AdminController(ICurrentUser currentUser) : Controller
{
    protected const int PageSize = 20;

    protected Guid AdminId => currentUser.RequireId();

    /// <summary>Goes to the next page with what happened in one message.</summary>
    protected IActionResult Finish(ServiceResult result, string action, object? routeValues = null)
    {
        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction(action, routeValues);
    }
}
