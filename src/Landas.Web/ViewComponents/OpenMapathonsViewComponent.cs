using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.ViewComponents;

/// <summary>The newest open mapathons, for the "Mapathons" part of the Help out page.</summary>
public class OpenMapathonsViewComponent(IMapathonService mapathons) : ViewComponent
{
    private const int Shown = 3;

    public async Task<IViewComponentResult> InvokeAsync() => View(await mapathons.OpenNowAsync(Shown, HttpContext.RequestAborted));
}
