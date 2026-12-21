using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Landas.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>One person's whole life with an account, through the real forms.</summary>
[TestFixture, Category("Journey")]
public partial class AccountJourneyTests : DatabaseTest
{
    private const string NewPassword = "a brand new password";

    [Test]
    public async Task A_person_registers_signs_in_recovers_exports_and_deletes_the_account_leaving_nothing_behind()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act: register, and see the recovery codes once.
        using var registered = await browser.PostFormAsync("/account/register", "/account/register",
            ("UserName", "journey_walker"), ("Password", Password), ("PasswordAgain", Password));
        var codesPage = await browser.GetStringAsync("/account/codes");
        var codes = Code().Matches(codesPage).Select(m => m.Groups[1].Value).ToList();

        // Assert
        var user = await Db.Users.SingleAsync(u => u.UserName == "journey_walker");
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(codes, Has.Count.EqualTo(8));
        Assert.That(await Db.RecoveryCodes.CountAsync(c => c.UserId == user.Id), Is.EqualTo(8));
        Assert.That(await Db.RecoveryCodes.AnyAsync(c => codes.Contains(c.CodeHash)), Is.False, "only hashes are stored");

        // Act: a bad registration and a second one with the same name.
        using var other = App.CreateBrowser();
        using var taken = await other.PostFormAsync("/account/register", "/account/register",
            ("UserName", "JOURNEY_WALKER"), ("Password", Password), ("PasswordAgain", Password));
        using var tooShort = await other.PostFormAsync("/account/register", "/account/register",
            ("UserName", "short_one"), ("Password", "tiny"), ("PasswordAgain", "tiny"));

        // Assert
        Assert.That(taken.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the form comes back with a message");
        Assert.That(tooShort.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.Users.CountAsync(u => u.UserName!.StartsWith("journey_") || u.UserName == "short_one"), Is.EqualTo(1));

        // Act: sign in with a wrong password, then the right one.
        using var wrong = await other.PostFormAsync("/account/login", "/account/login",
            ("UserName", "journey_walker"), ("Password", "not the password"), ("RememberMe", "false"));
        using var stillOut = await other.GetAsync("/account/manage");
        using var signedIn = await App.SignInAsync("journey_walker", Password);
        var manage = await signedIn.GetStringAsync("/account/manage");

        // Assert
        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(stillOut.Headers.Location!.AbsolutePath, Is.EqualTo("/account/login"));
        Assert.That(manage, Does.Contain("journey_walker"));

        // Act: change the password, first with a wrong current one.
        using var wrongCurrent = await signedIn.PostFormAsync("/account/password", "/account/password",
            ("CurrentPassword", "nope nope nope"), ("NewPassword", NewPassword), ("NewPasswordAgain", NewPassword));
        using var changed = await signedIn.PostFormAsync("/account/password", "/account/password",
            ("CurrentPassword", Password), ("NewPassword", NewPassword), ("NewPasswordAgain", NewPassword));

        // Assert
        Assert.That(wrongCurrent.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        using var oldPassword = await App.CreateBrowser().PostFormAsync("/account/login", "/account/login",
            ("UserName", "journey_walker"), ("Password", Password), ("RememberMe", "false"));
        Assert.That(oldPassword.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the old password no longer works");
        using var newLogin = await App.SignInAsync("journey_walker", NewPassword);

        // Act: forget the password and come back with a recovery code.
        var lost = App.CreateBrowser();
        using var badCode = await lost.PostFormAsync("/account/recover", "/account/recover",
            ("Code", "AAAAA-AAAAA-AAAAA-AAAAA"), ("NewPassword", "recovered password"), ("NewPasswordAgain", "recovered password"));
        using var recovered = await lost.PostFormAsync("/account/recover", "/account/recover",
            ("Code", codes[0]), ("NewPassword", "recovered password"), ("NewPasswordAgain", "recovered password"));
        using var again = await App.CreateBrowser().PostFormAsync("/account/recover", "/account/recover",
            ("Code", codes[0]), ("NewPassword", "another password!"), ("NewPasswordAgain", "another password!"));

        // Assert
        Assert.That(badCode.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(recovered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await lost.GetStringAsync("/account/manage"), Does.Contain("journey_walker"), "recovery signs the person in");
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.OK), "a code works once");
        Assert.That(await Reload().RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt != null), Is.EqualTo(1));

        // Act: export the data.
        using var export = await lost.PostFormAsync("/account/manage", "/account/export");
        var json = JsonDocument.Parse(await export.Content.ReadAsStringAsync());

        // Assert
        Assert.That(export.Content.Headers.ContentDisposition!.FileName, Is.EqualTo("landas-my-data.json"));
        Assert.That(json.RootElement.GetProperty("account").GetProperty("userName").GetString(), Is.EqualTo("journey_walker"));
        Assert.That(json.RootElement.GetProperty("recoveryCodes").GetArrayLength(), Is.EqualTo(8));

        // Act: delete the account, first with a wrong password.
        using var refused = await lost.PostFormAsync("/account/delete", "/account/delete", ("Password", "wrong wrong wrong"));
        Assert.That(await Db.Users.AnyAsync(u => u.Id == user.Id), Is.True, "a wrong password deletes nothing");
        using var deleted = await lost.PostFormAsync("/account/delete", "/account/delete", ("Password", "recovered password"));

        // Assert
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Reload();
        Assert.That(await Db.Users.AnyAsync(u => u.Id == user.Id), Is.False);
        Assert.That(await Db.RecoveryCodes.AnyAsync(c => c.UserId == user.Id), Is.False);
        Assert.That(await Db.UserSettings.AnyAsync(s => s.UserId == user.Id), Is.False);
        Assert.That(await Db.RoleGrants.AnyAsync(g => g.UserId == user.Id), Is.False);
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.ActorId == user.Id), Is.False);
        using var gone = await App.CreateBrowser().PostFormAsync("/account/login", "/account/login",
            ("UserName", "journey_walker"), ("Password", "recovered password"), ("RememberMe", "false"));
        Assert.That(gone.StatusCode, Is.EqualTo(HttpStatusCode.OK), "nobody can sign in as them");
        Assert.That((await lost.GetAsync("/account/manage")).Headers.Location!.AbsolutePath, Is.EqualTo("/account/login"));
    }

    [GeneratedRegex("<code[^>]*>([^<]+)</code>")]
    private static partial Regex Code();
}
