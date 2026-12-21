using System.Net;
using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Landas.Tests.Pages;

/// <summary>The coverage page, with a made-up list in place of the published file. These pages need no database.</summary>
public class CoveragePageTests
{
    private static readonly CoverageIndex Published = new("2026-12-12",
    [
        new CoverageArea("r103716", "Makati", "Metro Manila", "well", 0.91),
        new CoverageArea("r106569", "Quezon City", "Metro Manila", "partly", 0.44),
        new CoverageArea("r113858", "Parañaque", "Metro Manila", "not", 0.34)
    ]);

    private sealed class FakeCoverage(CoverageIndex? index) : ICoverageService
    {
        public Task<CoverageIndex?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(index);
    }

    private static WebApplicationFactory<Program> AppWith(CoverageIndex? index) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Testing");
            host.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<ICoverageService>(new FakeCoverage(index))));
        });

    private static HttpClient BrowserOf(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [Test]
    public async Task The_page_lists_the_areas_and_when_the_data_is_from()
    {
        // Arrange
        using var app = AppWith(Published);
        using var browser = BrowserOf(app);

        // Act
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync("/about/coverage"));

        // Assert
        Assert.That(html, Does.Contain("Makati").And.Contain("Quezon City").And.Contain("91%"));
        Assert.That(html, Does.Contain("3 found").And.Contain("2026-12-12"));
    }

    [Test]
    public async Task A_search_ignores_accents_and_a_search_with_no_match_says_so()
    {
        // Arrange
        using var app = AppWith(Published);
        using var browser = BrowserOf(app);

        // Act
        var found = WebUtility.HtmlDecode(await browser.GetStringAsync("/about/coverage?q=paranaque"));
        var none = await browser.GetStringAsync("/about/coverage?q=atlantis");

        // Assert
        Assert.That(found, Does.Contain("Parañaque").And.Not.Contain("Makati"));
        Assert.That(none, Does.Contain("No matching area").And.Not.Contain("Makati"));
    }

    [Test]
    public async Task When_the_list_cannot_be_loaded_the_page_says_so_in_plain_words()
    {
        // Arrange
        using var app = AppWith(null);
        using var browser = BrowserOf(app);

        // Act
        using var response = await browser.GetAsync("/about/coverage");

        // Assert
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Can't load street coverage").And.Contain("Try again"));
    }
}
