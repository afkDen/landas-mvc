using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Controllers;

/// <summary>Walking a chosen route, step by step.</summary>
public class GoController : Controller
{
    [HttpGet("/go")]
    public IActionResult Index() => View();
}
