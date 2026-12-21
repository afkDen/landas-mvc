using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Pages;

/// <summary>What an old session may still do, and what being signed in does not allow.</summary>
public class SessionTests : DatabaseTest
{
    [Test]
    public async Task A_new_password_signs_out_every_other_browser_at_once()
    {
        // Arrange
        var user = await AddUserAsync();
        using var here = await App.SignInAsync(user.UserName!, Password);
        using var elsewhere = await App.SignInAsync(user.UserName!, Password);

        // Act
        using var changed = await here.PostFormAsync("/account/password", "/account/password",
            ("CurrentPassword", Password), ("NewPassword", "a brand new password"), ("NewPasswordAgain", "a brand new password"));
        using var stillHere = await here.GetAsync("/account/manage");
        using var signedOut = await elsewhere.GetAsync("/account/manage");

        // Assert
        Assert.That(changed.Headers.Location?.ToString(), Is.EqualTo("/account/manage"));
        Assert.That(stillHere.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(signedOut.Headers.Location!.AbsolutePath, Is.EqualTo("/account/login"));
    }

    [TestCase("/account/manage")]
    [TestCase("/reports/mine")]
    public async Task The_cookie_of_a_deleted_account_only_leads_to_the_sign_in_page(string page)
    {
        // Arrange
        var user = await AddUserAsync();
        using var elsewhere = await App.SignInAsync(user.UserName!, Password);
        using var here = await App.SignInAsync(user.UserName!, Password);
        await here.PostFormAsync("/account/delete", "/account/delete", ("Password", Password));
        Assert.That(await Db.Users.AnyAsync(u => u.Id == user.Id), Is.False);

        // Act
        using var personal = await elsewhere.GetAsync(page);
        using var open = await elsewhere.GetAsync("/reports");

        // Assert
        Assert.That(personal.Headers.Location?.AbsolutePath, Is.EqualTo("/account/login"));
        Assert.That(open.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_removed_admin_cannot_read_the_admin_pages_anymore()
    {
        // Arrange
        var (admin, other) = (await AddUserAsync(), await AddUserAsync());
        foreach (var person in new[] { admin, other })
        {
            await Get<IRoleGrantService>().GrantAsync(null, person.Id, StaffRole.Admin, null);
        }

        using var browser = await App.SignInAsync(admin.UserName!, Password);
        using var before = await browser.GetAsync("/admin/roles");
        var grant = await Db.RoleGrants.SingleAsync(g => g.UserId == admin.Id);

        // Act
        await Get<IRoleGrantService>().RevokeAsync(other.Id, grant.Id);
        using var after = await browser.GetAsync("/admin/roles");

        // Assert
        Assert.That(before.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(after.Headers.Location?.AbsolutePath, Is.EqualTo("/error/403"));
    }

    [Test]
    public async Task A_signed_in_person_cannot_make_another_account()
    {
        // Arrange
        var user = await AddUserAsync();
        using var browser = await App.SignInAsync(user.UserName!, Password);

        // Act
        using var response = await browser.PostFormAsync("/you", "/account/register",
            ("UserName", "second_self"), ("Password", Password), ("PasswordAgain", Password));

        // Assert
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo("/account/manage"));
        Assert.That(await Db.Users.AnyAsync(u => u.UserName == "second_self"), Is.False);
    }

    [Test]
    public async Task A_new_passkey_needs_the_password()
    {
        // Arrange
        var user = await AddUserAsync();
        using var browser = await App.SignInAsync(user.UserName!, Password);

        // Act
        using var without = await browser.PostFormAsync("/account/manage", "/account/passkeys/options");
        using var with = await browser.PostFormAsync("/account/manage", "/account/passkeys/options", ("password", Password));

        // Assert
        Assert.That(without.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await without.Content.ReadAsStringAsync(), Does.Contain("That password is not right."));
        Assert.That(await with.Content.ReadAsStringAsync(), Does.Contain("challenge"));
    }
}
