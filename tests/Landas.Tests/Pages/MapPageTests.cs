using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Landas.Tests.Pages;

[TestFixture]
public partial class MapPageTests
{
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void Start() => _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseEnvironment("Testing"));

    [OneTimeTearDown]
    public void Stop() => _factory.Dispose();

    [SetUp]
    public void OpenBrowser() => _client = _factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

    [TearDown]
    public void CloseBrowser() => _client.Dispose();

    [TestCase("/", "home")]
    [TestCase("/place/n123", "home")]
    [TestCase("/station/lrt1-carriedo", "home")]
    [TestCase("/plan", "plan")]
    [TestCase("/go", "go")]
    public async Task Map_page_mounts_its_screen_and_brings_the_context(string address, string screen)
    {
        // Act
        var html = await _client.GetStringAsync(address);
        var context = ReadContext(html);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain($"data-landas-screen=\"{screen}\""));
            Assert.That(html, Does.Contain("src=\"/app/screens.js\""), "a version in the address would start the screens twice");
            Assert.That(context.GetProperty("user").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(context.GetProperty("antiforgeryToken").GetString(), Is.Not.Empty);
        });
    }

    /// <summary>The phone keeps only pages that say they were made for nobody.</summary>
    [TestCase("/")]
    [TestCase("/plan")]
    [TestCase("/go")]
    [TestCase("/offline")]
    [TestCase("/offline/no-signal")]
    public async Task Page_the_phone_may_keep_says_it_has_no_account(string address)
    {
        // Act
        var html = await _client.GetStringAsync(address);

        // Assert
        Assert.That(html, Does.Contain("data-account=\"\"").And.Contain("/app/device.js"));
    }

    [Test]
    public async Task Context_call_gives_a_fresh_token_and_is_never_stored()
    {
        // Act
        var response = await _client.GetAsync("/api/map/context");
        var context = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(context.GetProperty("antiforgeryToken").GetString(), Is.Not.Empty);
            Assert.That(context.GetProperty("user").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task Context_follows_the_chosen_language_and_theme()
    {
        // Arrange
        _client.DefaultRequestHeaders.Add("Cookie", "landas.language=c%3Dfil-PH%7Cuic%3Dfil-PH; landas.display=dark.large.normal.on");

        // Act
        var context = ReadContext(await _client.GetStringAsync("/"));

        // Assert
        Assert.That((context.GetProperty("language").GetString(), context.GetProperty("theme").GetString()), Is.EqualTo(("fil", "dark")));
    }

    [TestCase("/api/weather")]
    [TestCase("/api/weather?cell=14.5995,120.9842")]
    public async Task Weather_refuses_anything_but_a_map_cell(string address)
    {
        // Act
        var response = await _client.GetAsync(address);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private static JsonElement ReadContext(string html) =>
        JsonSerializer.Deserialize<JsonElement>(ContextBlock().Match(html).Groups[1].Value);

    [GeneratedRegex("""<script type="application/json" id="landas-context">(.+?)</script>""")]
    private static partial Regex ContextBlock();
}
