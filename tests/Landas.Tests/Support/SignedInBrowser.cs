using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Landas.Tests.Support;

public static class SignedInBrowser
{
    /// <summary>
    /// A browser that already holds this person's session cookie, so a test about another page does not depend on the
    /// sign-in form. Give the roles first: they are written into the cookie.
    /// </summary>
    public static async Task<HttpClient> CreateBrowserForAsync(this LandasApp app, ApplicationUser user)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
        var principal = await principals.CreateAsync((await users.FindByIdAsync(user.Id.ToString()))!);

        var cookies = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var properties = new AuthenticationProperties
        {
            IssuedUtc = app.Clock.GetUtcNow(),
            ExpiresUtc = app.Clock.GetUtcNow().AddDays(30)
        };
        var ticket = cookies.TicketDataFormat.Protect(
            new AuthenticationTicket(principal, properties, IdentityConstants.ApplicationScheme));

        var browser = app.CreateBrowser();
        browser.DefaultRequestHeaders.Add("Cookie", $"{cookies.Cookie.Name}={ticket}");
        return browser;
    }
}
