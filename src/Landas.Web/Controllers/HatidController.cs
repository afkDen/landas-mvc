using Landas.Web.Services.Accounts;
using Landas.Web.Services.Hatid;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>
/// The pages of live sharing. The walk, the key and every position stay in the browser, so these pages carry only words;
/// the files in wwwroot/js/hatid do the rest.
/// </summary>
public class HatidController(IHatidService hatid, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    [HttpGet("hatid")]
    public IActionResult Index() => View();

    /// <summary>The line that says sharing is on, and "Are you OK?". Fetched by any page while a walk is shared.</summary>
    [HttpGet("hatid/bar")]
    public IActionResult Bar() => PartialView("_Bar");

    [Authorize]
    [HttpPost("hatid/stop-all")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StopAll(CancellationToken cancellationToken)
    {
        var count = await hatid.EndAllAsync(currentUser.RequireId(), cancellationToken);
        TempData["Success"] = text["hatid_stopall_done", new { count }].Value;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>What a contact opens. The server cannot check the link: its key never arrives here.</summary>
    [HttpGet("h/{id}")]
    public IActionResult Viewer(string id) => View(model: id);
}
