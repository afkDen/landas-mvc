using System.Net;
using Landas.Tests.Support;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class AccountServiceTests : DatabaseTest
{
    private IAccountService Accounts => Get<IAccountService>();

    /// <summary>Signing in writes a cookie, so the service needs a request to write it to.</summary>
    [SetUp]
    public void OpenRequest() =>
        Get<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = Services };

    [Test]
    public async Task Register_saves_the_account_and_only_hashes_of_its_codes()
    {
        // Act
        var result = await Accounts.RegisterAsync(" New_Walker ", Password, "fil");

        // Assert
        var user = await Reload().Users.SingleAsync(u => u.UserName == "new_walker");
        var stored = await Db.RecoveryCodes.Where(c => c.UserId == user.Id).Select(c => c.CodeHash).ToListAsync();
        Assert.That(user.Language, Is.EqualTo("fil"));
        Assert.That(result.Value, Has.Count.EqualTo(8).And.Unique);
        Assert.That(stored, Has.Count.EqualTo(8));
        Assert.That(stored.Intersect(result.Value), Is.Empty);
    }

    [Test]
    public async Task Register_refuses_a_name_that_is_taken_in_any_case()
    {
        // Arrange
        await AddUserAsync("ana_cruz");

        // Act
        var result = await Accounts.RegisterAsync("Ana_Cruz", Password, "en");

        // Assert
        Assert.That(result.FieldErrors["UserName"], Is.EqualTo("account_error_username_taken"));
    }

    [TestCase("ab", Password, "UserName")]
    [TestCase("name with spaces", Password, "UserName")]
    [TestCase("a_name_that_is_longer_than_24", Password, "UserName")]
    [TestCase("short_password", "short", "Password")]
    [TestCase("same_letters", "aaaaaaaaaaaaaaa", "Password")]
    public async Task Register_refuses_bad_input_and_saves_nothing(string userName, string password, string field)
    {
        // Act
        var result = await Accounts.RegisterAsync(userName, password, "en");

        // Assert
        Assert.That(result.FieldErrors, Contains.Key(field));
        Assert.That(await Reload().Users.AnyAsync(u => u.UserName == userName), Is.False);
    }

    [Test]
    public async Task Five_wrong_passwords_make_that_address_wait_but_nobody_else()
    {
        // Arrange
        var user = await AddUserAsync();
        ComeFrom("203.0.113.5");
        for (var i = 0; i < 5; i++)
        {
            await Accounts.SignInAsync(user.UserName!, "wrong password", false);
        }

        // Act
        var sameAddress = await Accounts.SignInAsync(user.UserName!, Password, false);
        ComeFrom("198.51.100.7");
        var atHome = await Accounts.SignInAsync(user.UserName!, Password, false);
        ComeFrom("203.0.113.5");
        App.Clock.Advance(SignInTries.Wait);
        var later = await Accounts.SignInAsync(user.UserName!, Password, false);

        // Assert
        Assert.That(sameAddress.MessageKey, Is.EqualTo("account_error_locked"));
        Assert.That(atHome.Succeeded, Is.True, "a stranger cannot keep the person out");
        Assert.That(later.Succeeded, Is.True);
    }

    [Test]
    public async Task Tries_for_a_name_nobody_has_are_answered_the_same_way()
    {
        // Arrange
        var user = await AddUserAsync();

        async Task<List<string?>> TryAsync(string userName)
        {
            var answers = new List<string?>();
            for (var i = 0; i < 7; i++)
            {
                answers.Add((await Accounts.SignInAsync(userName, "wrong password", false)).MessageKey);
            }

            return answers;
        }

        // Act
        var known = await TryAsync(user.UserName!);
        var unknown = await TryAsync("no_such_walker");

        // Assert
        Assert.That(unknown, Is.EqualTo(known));
        Assert.That(known.Last(), Is.EqualTo("account_error_locked"));
    }

    [Test]
    public async Task Wrong_passwords_while_signed_in_do_not_stop_a_later_sign_in()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        for (var i = 0; i < 8; i++)
        {
            await Accounts.CheckPasswordAsync(user.Id, "wrong password");
        }

        // Assert
        Assert.That((await Accounts.SignInAsync(user.UserName!, Password, false)).Succeeded, Is.True);
    }

    [Test]
    public async Task A_wrong_password_and_an_unknown_name_get_the_same_answer()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var wrongPassword = await Accounts.SignInAsync(user.UserName!, "wrong password", false);
        var unknownName = await Accounts.SignInAsync("nobody_here", Password, false);

        // Assert
        Assert.That(wrongPassword.MessageKey, Is.EqualTo("account_error_signin"));
        Assert.That(unknownName.MessageKey, Is.EqualTo(wrongPassword.MessageKey));
    }

    [Test]
    public async Task A_recovery_code_sets_a_new_password_once_and_ends_the_wait()
    {
        // Arrange
        var user = await AddUserAsync();
        var code = (await Get<IRecoveryCodeService>().ReplaceAsync(user.Id))[0];
        for (var i = 0; i < 5; i++)
        {
            await Accounts.SignInAsync(user.UserName!, "wrong password", false);
        }

        // Act: people type codes in small letters and without the dashes.
        var first = await Accounts.RecoverAsync(code.ToLowerInvariant().Replace("-", " "), "a brand new password");
        var second = await Accounts.RecoverAsync(code, "yet another password");

        // Assert
        Assert.That(first.Value, Is.EqualTo(user.UserName));
        Assert.That(second.FieldErrors, Contains.Key("Code"));
        Assert.That((await Accounts.SignInAsync(user.UserName!, "a brand new password", false)).Succeeded, Is.True);
        Assert.That(await Get<IRecoveryCodeService>().CountLeftAsync(user.Id), Is.EqualTo(7));
    }

    [Test]
    public async Task A_weak_new_password_does_not_use_up_the_code()
    {
        // Arrange
        var user = await AddUserAsync();
        var code = (await Get<IRecoveryCodeService>().ReplaceAsync(user.Id))[0];

        // Act
        var result = await Accounts.RecoverAsync(code, "short");

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("NewPassword"));
        Assert.That(await Get<IRecoveryCodeService>().CountLeftAsync(user.Id), Is.EqualTo(8));
    }

    [Test]
    public async Task New_codes_replace_the_old_ones()
    {
        // Arrange
        var user = await AddUserAsync();
        var codes = Get<IRecoveryCodeService>();
        var old = (await codes.ReplaceAsync(user.Id))[0];

        // Act
        var fresh = (await codes.ReplaceAsync(user.Id))[0];

        // Assert
        Assert.That(await codes.FindOwnerAsync(old), Is.Null);
        Assert.That(await codes.FindOwnerAsync(fresh), Is.EqualTo(user.Id));
    }

    private void ComeFrom(string address) =>
        Get<IHttpContextAccessor>().HttpContext!.Connection.RemoteIpAddress = IPAddress.Parse(address);

    [Test]
    public async Task Changing_the_password_needs_the_current_one()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Accounts.ChangePasswordAsync(user.Id, "wrong password", "a brand new password");

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("CurrentPassword"));
        Assert.That((await Accounts.SignInAsync(user.UserName!, Password, false)).Succeeded, Is.True);
    }
}
