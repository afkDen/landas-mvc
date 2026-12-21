using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Controllers;

/// <summary>Choosing a walk between two places.</summary>
public class PlanController : Controller
{
    [HttpGet("/plan")]
    public IActionResult Index() => View();
}
