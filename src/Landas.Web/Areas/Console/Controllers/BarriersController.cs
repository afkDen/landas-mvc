using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Console;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Areas.Console.Controllers;

/// <summary>The confirmed barriers of an area and the page of one barrier with its repair.</summary>
[Route("console/barriers")]
public class BarriersController(
    IConsoleAreas areas,
    ICurrentUser currentUser,
    IBarrierService barriers,
    IProblemKindService problemKinds) : ConsoleController(areas, currentUser)
{
    private const int PageSize = 10;

    [HttpGet("")]
    public async Task<IActionResult> Index(
        string? place, BarrierGroup? show, string? kind, int page = 1, CancellationToken cancellationToken = default)
    {
        var (head, stop) = await OpenAreaAsync(place, "console_barriers_title", "console_barriers_intro", cancellationToken);
        if (stop is not null)
        {
            return stop;
        }

        var counts = await barriers.CountAsync(head.Area!, cancellationToken);
        var list = await barriers.ListAsync(head.Area!, show, kind, page, PageSize, cancellationToken);
        var kinds = await problemKinds.ListAsync(cancellationToken);
        return View(new BarrierIndex(
            head, counts, list.Items, show, kind, kinds, PagerPage.For(page, list.Total, PageSize)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var details = await barriers.FindAsync(OfficerId, id, cancellationToken);
        if (details is null)
        {
            return NotFound();
        }

        ViewData["Area"] = details.Barrier.AreaCode;
        return View(details);
    }
}
