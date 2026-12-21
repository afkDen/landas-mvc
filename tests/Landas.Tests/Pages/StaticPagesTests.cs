using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Landas.Tests.Pages;

[TestFixture]
public class StaticPagesTests
{
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    /// <summary>These pages need no database. Outside Development the app does not create one at the start.</summary>
    [OneTimeSetUp]
    public void Start() => _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseEnvironment("Testing"));

    [SetUp]
    public void OpenBrowser() => _client = _factory.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [TearDown]
    public void CloseBrowser() => _client.Dispose();

    [OneTimeTearDown]
    public void Stop() => _factory.Dispose();

    [TestCase("/you")]
    [TestCase("/settings")]
    [TestCase("/privacy")]
    [TestCase("/safety")]
    [TestCase("/about/data")]
    [TestCase("/offline")]
    [TestCase("/offline/no-signal")]
    public async Task Page_opens(string address)
    {
        // Act
        var response = await _client.GetAsync(address);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Unknown_address_shows_the_friendly_404()
    {
        // Act
        var response = await _client.GetAsync("/no-such-page");
        var html = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(html, Does.Contain("Page not found"));
        });
    }

    [Test]
    public async Task SavingSettings_redirects_and_changes_the_next_page()
    {
        // Arrange
        var token = await ReadToken();

        // Act
        var saved = await _client.PostAsync("/settings", Form(token, language: "fil", theme: "dark"));
        var next = await _client.GetStringAsync("/settings");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(next, Does.Contain("lang=\"fil\"").And.Contain("data-theme=\"dark\""));
            Assert.That(next, Does.Contain("Naka-save na ang mga pinili mo."));
        });
    }

    [Test]
    public async Task SavingSettings_with_an_unknown_theme_is_refused()
    {
        // Arrange
        var token = await ReadToken();

        // Act
        var response = await _client.PostAsync("/settings", Form(token, language: "en", theme: "pink"));
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(cookies, Has.None.StartsWith("landas."));
        });
    }

    [Test]
    public async Task SavingSettings_without_a_token_is_refused()
    {
        // Act
        var response = await _client.PostAsync("/settings", Form(token: "", language: "en", theme: "dark"));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task LanguageSwitch_never_sends_people_to_another_site()
    {
        // Arrange
        var token = await ReadToken();
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["language"] = "fil", ["returnUrl"] = "https://example.com/",
        });

        // Act
        var response = await _client.PostAsync("/settings/language", form);

        // Assert
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/you"));
    }

    [Test]
    public async Task ServiceWorker_may_serve_the_whole_site()
    {
        // Act
        var response = await _client.GetAsync("/app/sw.js");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Headers.GetValues("Service-Worker-Allowed"), Is.EqualTo(new[] { "/" }));
        });
    }

    [Test]
    public async Task PartsPage_is_hidden_outside_development()
    {
        // Arrange
        await using var live = _factory.WithWebHostBuilder(host => host.UseEnvironment("Production"));
        using var client = live.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        // Act
        var response = await client.GetAsync("/dev/ui");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private async Task<string> ReadToken()
    {
        var html = await _client.GetStringAsync("/settings");
        return Regex.Match(html, "__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
    }

    private static FormUrlEncodedContent Form(string token, string language, string theme) => new(new Dictionary<string, string>
    {
        ["__RequestVerificationToken"] = token, ["Language"] = language, ["Theme"] = theme, ["Text"] = "regular", ["Motion"] = "true",
    });
}
