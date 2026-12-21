using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Controllers;

/// <summary>The map, and a place or station opened on it.</summary>
public class HomeController : Controller
{
    [HttpGet("/")]
    [HttpGet("/place/{id}")]
    [HttpGet("/station/{slug}")]
    public IActionResult Index() => View();
}
