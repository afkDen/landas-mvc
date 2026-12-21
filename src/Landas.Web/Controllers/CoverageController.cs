using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Controllers;

/// <summary>"How well areas are checked": the published list of cities, searchable, a page at a time.</summary>
public class CoverageController(ICoverageService coverage) : Controller
{
    [HttpGet("about/coverage")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        var index = await coverage.GetAsync(cancellationToken);
        return View(new CoveragePage(index?.Search(q, page), q, index?.ExtractDate ?? ""));
    }
}
