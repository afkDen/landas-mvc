using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.ViewComponents;

/// <summary>The newest reported problems, for the "Reported problems" part of the Help out page.</summary>
public class ReportedProblemsViewComponent(IReportedProblems problems) : ViewComponent
{
    private const int Shown = 3;

    public async Task<IViewComponentResult> InvokeAsync() => View(await problems.LatestAsync(Shown, HttpContext.RequestAborted));
}
