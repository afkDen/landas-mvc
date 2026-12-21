using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>
/// Adds, removes and signs in with passkeys. <c>wwwroot/js/passkey.js</c> asks for the options, the browser asks for the
/// fingerprint or PIN, and an ordinary form posts the answer. Adding one asks for the password, because a passkey made by
/// someone who found an open phone would let them back in for good.
/// </summary>
[Authorize]
[Route("account/passkeys")]
public class PasskeysController(
    IPasskeyService passkeys, IAccountService accounts, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    [HttpPost("options")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.PasswordCheck)]
    public async Task<IActionResult> Options(string? password)
    {
        var check = await accounts.CheckPasswordAsync(currentUser.RequireId(), password ?? "");
        return check.Succeeded
            ? Content(await passkeys.GetCreationOptionsAsync(currentUser.RequireId()), "application/json")
            : this.ToProblem(check, text);
    }

    [HttpPost("add")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.PasswordCheck)]
    public async Task<IActionResult> Add(string? credential, string? name, string? password)
    {
        var check = await accounts.CheckPasswordAsync(currentUser.RequireId(), password ?? "");
        return BackToAccount(check.Succeeded
            ? await passkeys.AddAsync(currentUser.RequireId(), credential ?? "", name ?? "")
            : check);
    }

    [HttpPost("remove")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Remove(string? id) =>
        BackToAccount(await passkeys.RemoveAsync(currentUser.RequireId(), id ?? ""));

    [AllowAnonymous]
    [HttpPost("login-options")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> LoginOptions() =>
        Content(await passkeys.GetSignInOptionsAsync(), "application/json");

    [AllowAnonymous]
    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.SignIn)]
    public async Task<IActionResult> Login(string? credential, string? returnUrl)
    {
        var result = await passkeys.SignInAsync(credential ?? "");
        if (!result.Succeeded)
        {
            TempData["Error"] = result.MessageKey;
            return RedirectToAction("Login", "Account", new { returnUrl });
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect("~/");
    }

    private RedirectToActionResult BackToAccount(ServiceResult result)
    {
        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return RedirectToAction("Manage", "Account");
    }
}
