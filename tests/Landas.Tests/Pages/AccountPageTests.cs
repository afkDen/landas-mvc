using System.Net;
using Landas.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Pages;

public class AccountPageTests : DatabaseTest
{
    [Test]
    public async Task A_new_account_sees_its_codes_once_and_then_its_own_page()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var registered = await browser.PostFormAsync("/account/register", "/account/register",
            ("UserName", "page_walker"), ("Password", Password), ("PasswordAgain", Password));
        var firstVisit = await browser.GetStringAsync("/account/codes");
        var secondVisit = await browser.GetStringAsync("/account/codes");

        // Assert
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(registered.Headers.Location!.ToString(), Is.EqualTo("/account/codes"));
        Assert.That(firstVisit, Does.Contain("<code"));
        Assert.That(secondVisit, Does.Not.Contain("<code"));
        Assert.That(await browser.GetStringAsync("/account/manage"), Does.Contain("page_walker"));
    }

    [Test]
    public async Task A_form_without_the_antiforgery_token_is_refused()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.PostAsync("/account/register", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["UserName"] = "no_token", ["Password"] = Password, ["PasswordAgain"] = Password }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Db.Users.AnyAsync(u => u.UserName == "no_token"), Is.False);
    }

    [Test]
    public async Task A_form_with_mistakes_comes_back_with_a_plain_message()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.PostFormAsync("/account/register", "/account/register",
            ("UserName", "a b"), ("Password", Password), ("PasswordAgain", "something else"));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Use 3 to 24 letters, numbers or underscores."));
        Assert.That(html, Does.Not.Contain("form_error_").And.Not.Contain("account_error_"));
    }

    [TestCase("/account/manage", "/account/manage")]
    [TestCase("https://evil.example/", "/")]
    [TestCase("//evil.example/", "/")]
    public async Task Signing_in_returns_only_to_a_page_of_this_site(string returnUrl, string expected)
    {
        // Arrange
        var user = await AddUserAsync();
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.PostFormAsync(
            "/account/login", $"/account/login?returnUrl={Uri.EscapeDataString(returnUrl)}",
            ("UserName", user.UserName!), ("Password", Password), ("RememberMe", "false"));

        // Assert
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public async Task The_account_page_asks_signed_out_people_to_sign_in()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.GetAsync("/account/manage");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.AbsolutePath, Is.EqualTo("/account/login"));
    }

    [Test]
    public async Task Pages_allow_the_map_but_no_inline_scripts()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.GetAsync("/account/login");

        // Assert
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.That(policy, Does.Contain("script-src 'self' 'wasm-unsafe-eval';"));
        Assert.That(policy, Does.Contain("connect-src 'self' https://afkden.github.io;"));
        Assert.That(policy, Does.Not.Contain("unsafe-inline"));
        Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
    }

    [Test]
    public async Task A_browser_whose_account_was_deleted_elsewhere_is_signed_out()
    {
        // Arrange
        var walker = await AddUserAsync("gone_walker");
        using var browser = await App.CreateBrowserForAsync(walker);
        await Db.Users.Where(u => u.Id == walker.Id).ExecuteDeleteAsync();

        // Act
        using var answer = await browser.GetAsync("/account/manage");

        // Assert
        Assert.That(answer.Headers.Location?.AbsolutePath, Is.EqualTo("/account/login"));
        Assert.That(answer.Headers.GetValues("Set-Cookie"), Has.Some.StartsWith("landas_session=;"));
    }

    [Test]
    public async Task Too_many_tries_lead_to_the_wait_page()
    {
        // Arrange: the same app, but with only two sign-in tries allowed.
        using var strict = App.WithWebHostBuilder(host => host.UseSetting("RateLimits:SignIn", "2"));
        using var browser = strict.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

        // Act
        HttpResponseMessage? last = null;
        for (var i = 0; i < 3; i++)
        {
            last = await browser.PostFormAsync("/account/login", "/account/login", ("UserName", "nobody"), ("Password", "wrong password"));
        }

        // Assert
        Assert.That(last!.Headers.Location?.ToString(), Is.EqualTo("/account/wait"));
        Assert.That(last.Headers.RetryAfter, Is.Not.Null);
    }
}
