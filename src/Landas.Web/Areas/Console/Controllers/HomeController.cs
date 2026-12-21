using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Console;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Areas.Console.Controllers;

/// <summary>The console's overview: what needs the officer, and where many people meet problems.</summary>
[Route("console")]
public class HomeController(
    IConsoleAreas areas,
    ICurrentUser currentUser,
    IBarrierService barriers,
    IBusyAreaService busyAreas,
    IProblemKindService problemKinds) : ConsoleController(areas, currentUser)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? place, string? kind, CancellationToken cancellationToken)
    {
        var (head, stop) = await OpenAreaAsync(place, "console_tally_title", "console_intro", cancellationToken);
        if (stop is not null)
        {
            return stop;
        }

        var kinds = await problemKinds.ListAsync(cancellationToken);
        var kindCode = kinds.Any(k => k.Code == kind) ? kind : null;
        var counts = await barriers.CountAsync(head.Area!, cancellationToken);
        var busy = await busyAreas.FindAsync(head.Area!, kindCode, cancellationToken);
        var named = await busyAreas.NameAsync(busy.Areas, cancellationToken);
        return View(new ConsoleOverview(head, counts, named, busy.Hidden, busyAreas.Since, kinds, kindCode));
    }
}
