using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Console;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Areas.Console.Controllers;

/// <summary>
/// What every console page shares: who may open it, and the area at the top of the page. The address calls that area
/// <c>place</c>, because MVC already uses the word "area" for its own folders.
/// </summary>
[Area("Console")]
[Authorize(Roles = $"{nameof(StaffRole.Officer)},{nameof(StaffRole.Admin)}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class ConsoleController(IConsoleAreas areas, ICurrentUser currentUser) : Controller
{
    protected Guid OfficerId => currentUser.RequireId();

    /// <summary>Null when the area is not theirs.</summary>
    protected Task<ConsoleArea?> FindAreaAsync(string? code, CancellationToken cancellationToken) =>
        areas.FindAsync(OfficerId, code, cancellationToken);

    /// <summary>
    /// Reads the page's heading and its area. An area that is not theirs is "not found", so nobody learns what is there.
    /// </summary>
    protected async Task<(ConsoleHead Head, IActionResult? Stop)> OpenAreaAsync(
        string? code, string title, string intro, CancellationToken cancellationToken)
    {
        var choices = await areas.ListAsync(OfficerId, cancellationToken);
        var area = await FindAreaAsync(code, cancellationToken);
        var head = new ConsoleHead(area, choices, title, intro);
        if (area is not null)
        {
            // Read by the tabs, so moving to another tab keeps the area.
            ViewData["Area"] = area.Code;
            return (head, null);
        }

        return (head, choices.Count == 0 ? View("NoArea", head) : NotFound());
    }
}
