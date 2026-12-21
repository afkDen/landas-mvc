using Landas.Web.Localization;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Display;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Pages that need no data: You, Settings, Help out, the About pages and the error pages.</summary>
public class PagesController(IStringLocalizer text, IWebHostEnvironment environment) : Controller
{
    [HttpGet("you")]
    public IActionResult You() => View();

    [HttpGet("help")]
    public IActionResult Help() => View();

    [HttpGet("privacy")]
    public IActionResult Privacy() => View();

    [HttpGet("safety")]
    public IActionResult Safety() => View();

    [HttpGet("about/data")]
    public IActionResult AboutData() => View();

    /// <summary>The map areas saved on this phone. The page's script reads and changes them; the server never knows.</summary>
    [HttpGet("offline")]
    public IActionResult Offline() => View();

    /// <summary>The phone keeps this page and shows it in place of a page that needs a signal.</summary>
    [HttpGet("offline/no-signal")]
    public IActionResult NoSignal() => View();

    [HttpGet("settings")]
    public IActionResult Settings()
    {
        var look = DisplaySettings.FromCookie(Request.Cookies[DisplaySettings.CookieName]);
        return View(new SettingsForm
        {
            Language = TranslationFiles.IsFilipino ? "fil" : "en",
            Theme = look.Theme,
            Text = look.Text,
            HighContrast = look.HighContrast,
            Motion = look.Motion,
        });
    }

    [HttpPost("settings")]
    [ValidateAntiForgeryToken]
    public IActionResult Settings(SettingsForm form)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        new DisplaySettings(form.Theme, form.Text, form.HighContrast, form.Motion).Save(Response);
        LanguageCookie.Save(Response, form.Language);
        // The message is a key: the next page shows it in the language that was just chosen.
        TempData["Success"] = "ui_settings_saved";
        return RedirectToAction(nameof(Settings));
    }

    /// <summary>A quick language change from any page.</summary>
    [HttpPost("settings/language")]
    [ValidateAntiForgeryToken]
    public IActionResult Language(string language, string? returnUrl)
    {
        LanguageCookie.Save(Response, language);
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(You));
    }

    /// <summary>Every shared part in every state, for the people who build LANDAS.</summary>
    [HttpGet("dev/ui")]
    public IActionResult Showcase()
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        ModelState.AddModelError(nameof(ShowcaseForm.Place), text["form_error_required"]);
        return View(new ShowcaseForm());
    }

    /// <summary>The map layout with a panel and a pinned button, without a real map.</summary>
    [HttpGet("dev/ui/map")]
    public IActionResult ShowcaseMap() => environment.IsDevelopment() ? View() : NotFound();

    /// <summary>The map parts for forms and lists, on the real map.</summary>
    [HttpGet("dev/ui/map-parts")]
    public IActionResult ShowcaseMapParts() => environment.IsDevelopment() ? View() : NotFound();

    [Route("error/{code:int?}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error(int code = 500)
    {
        Response.StatusCode = code is >= 400 and < 600 ? code : 500;
        return View(Response.StatusCode);
    }
}
