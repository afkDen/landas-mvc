using System.Globalization;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>Making an account, signing in, and looking after it. Passkeys are in <see cref="PasskeysController"/>.</summary>
[Authorize]
[Route("account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AccountController(
    IAccountService accounts,
    IAccountDataService accountData,
    IRecoveryCodeService recoveryCodes,
    ICurrentUser currentUser,
    IStringLocalizer text) : Controller
{
    private const string NewCodes = "NewRecoveryCodes";

    [AllowAnonymous]
    [HttpGet("register")]
    public IActionResult Register() => currentUser.IsSignedIn ? RedirectToAction(nameof(Manage)) : View(new RegisterForm());

    [AllowAnonymous]
    [HttpPost("register")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Register)]
    public async Task<IActionResult> Register(RegisterForm form, CancellationToken cancellationToken)
    {
        if (currentUser.IsSignedIn)
        {
            return RedirectToAction(nameof(Manage));
        }

        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var result = await accounts.RegisterAsync(form.UserName, form.Password, language, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        return ShowCodesOnce(result.Value);
    }

    [AllowAnonymous]
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return currentUser.IsSignedIn ? GoBack(returnUrl) : View(new LoginForm());
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> Login(LoginForm form, string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await accounts.SignInAsync(form.UserName, form.Password, form.RememberMe);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        return GoBack(returnUrl);
    }

    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await accounts.SignOutAsync();
        TempData["Success"] = "account_signed_out";
        return LocalRedirect("~/");
    }

    [AllowAnonymous]
    [HttpGet("recover")]
    public IActionResult Recover() => View(new RecoverForm());

    [AllowAnonymous]
    [HttpPost("recover")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> Recover(RecoverForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await accounts.RecoverAsync(form.Code, form.NewPassword, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = "account_recovered";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet("manage")]
    public async Task<IActionResult> Manage(CancellationToken cancellationToken)
    {
        var overview = await accounts.GetOverviewAsync(currentUser.RequireId(), cancellationToken);
        if (overview is not null)
        {
            return View(overview);
        }

        // The account was deleted, but this browser still holds its cookie. Without signing out, the sign-in page
        // would send them straight back here.
        await accounts.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("password")]
    public IActionResult Password() => View(new ChangePasswordForm());

    [HttpPost("password")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.PasswordCheck)]
    public async Task<IActionResult> Password(ChangePasswordForm form)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await accounts.ChangePasswordAsync(currentUser.RequireId(), form.CurrentPassword, form.NewPassword);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = result.MessageKey;
        return RedirectToAction(nameof(Manage));
    }

    /// <summary>Shows new codes once, right after they were made. Any later visit asks for the password first.</summary>
    [HttpGet("codes")]
    public IActionResult Codes() => TempData[NewCodes] is string codes
        ? View("NewCodes", codes.Split(' '))
        : View(new ConfirmPasswordForm());

    [HttpPost("codes")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.PasswordCheck)]
    public async Task<IActionResult> Codes(ConfirmPasswordForm form, CancellationToken cancellationToken)
    {
        if (!await IsConfirmedAsync(form))
        {
            return View(form);
        }

        return ShowCodesOnce(await recoveryCodes.ReplaceAsync(currentUser.RequireId(), cancellationToken));
    }

    [HttpPost("export")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Export(CancellationToken cancellationToken)
    {
        var file = await accountData.ExportAsync(currentUser.RequireId(), cancellationToken);
        return File(file, "application/json", "landas-my-data.json");
    }

    [HttpGet("delete")]
    public IActionResult Delete() => View(new ConfirmPasswordForm());

    [HttpPost("delete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.PasswordCheck)]
    public async Task<IActionResult> Delete(ConfirmPasswordForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await accountData.DeleteAsync(currentUser.RequireId(), form.Password, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddErrors(result, text);
            return View(form);
        }

        TempData["Success"] = result.MessageKey;
        return LocalRedirect("~/");
    }

    /// <summary>Where a form sends people who tried too often.</summary>
    [AllowAnonymous]
    [HttpGet("wait")]
    public IActionResult Wait() => View();

    private async Task<bool> IsConfirmedAsync(ConfirmPasswordForm form)
    {
        if (ModelState.IsValid)
        {
            var result = await accounts.CheckPasswordAsync(currentUser.RequireId(), form.Password);
            if (!result.Succeeded)
            {
                ModelState.AddErrors(result, text);
            }
        }

        return ModelState.IsValid;
    }

    /// <summary>TempData travels in an encrypted cookie and is gone after the next page reads it.</summary>
    private RedirectToActionResult ShowCodesOnce(IReadOnlyList<string> codes)
    {
        TempData[NewCodes] = string.Join(' ', codes);
        return RedirectToAction(nameof(Codes));
    }

    /// <summary>Only ever to a page of this site, so a link cannot send people elsewhere after signing in.</summary>
    private IActionResult GoBack(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect("~/");
}
