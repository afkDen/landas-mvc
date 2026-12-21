using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Reports;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.ViewComponents;

/// <summary>The newest problems on the map now, for the "Reported problems" part of the Help out page.</summary>
public class ReportedProblemsViewComponent(IReportService reports) : ViewComponent
{
    private const int Shown = 3;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var page = await reports.GetListAsync(new ReportFilter(), HttpContext.RequestAborted);
        return View(page.Reports.Take(Shown).ToList());
    }
}
