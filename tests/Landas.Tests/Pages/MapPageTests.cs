using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Map;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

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
    [TestCase("/station/carriedo", "home")]
    [TestCase("/plan", "plan")]
    [TestCase("/go", "go")]
    public async Task Map_page_mounts_its_screen_and_brings_the_context(string address, string screen)
    {
        var html = await _client.GetStringAsync(address);
        var context = ReadContext(html);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain($"data-landas-screen=\"{screen}\""));
            Assert.That(html, Does.Contain("src=\"/app/screens.js\""), "a version in the address would start the screens twice");
            Assert.That(context.GetProperty("user").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(context.GetProperty("antiforgeryToken").GetString(), Is.Not.Empty);
        });
    }

    [Test]
    public async Task Context_follows_the_chosen_language_and_theme()
    {
        _client.DefaultRequestHeaders.Add("Cookie", "landas.language=c%3Dfil-PH%7Cuic%3Dfil-PH; landas.display=dark.large.normal.on");

        var context = ReadContext(await _client.GetStringAsync("/"));

        Assert.That((context.GetProperty("language").GetString(), context.GetProperty("theme").GetString()), Is.EqualTo(("fil", "dark")));
    }

    [Test]
    public async Task Context_holds_the_signed_in_walkers_own_choices()
    {
        // Arrange
        var home = new MapPlace("saved:1", "Bahay </script>", "pin", "Quiapo, Manila", 120.98, 14.59, "home");
        var ana = new SignedIn(Guid.NewGuid(), "ana");
        using var app = _factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services
            .AddSingleton<ICurrentUser>(ana)
            .AddSingleton<IWalkerChoices>(new OneWalker(ana.Id, new WalkerChoices(null, [home])))));
        using var browser = app.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        // Act
        var context = ReadContext(await browser.GetStringAsync("/"));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(context.GetProperty("user").GetProperty("name").GetString(), Is.EqualTo("ana"));
            Assert.That(context.GetProperty("savedPlaces")[0].Deserialize<MapPlace>(JsonSerializerOptions.Web), Is.EqualTo(home));
        });
    }

    [TestCase("/api/weather")]
    [TestCase("/api/weather?cell=14.5995,120.9842")]
    public async Task Weather_refuses_anything_but_a_map_cell(string address)
    {
        var response = await _client.GetAsync(address);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private static JsonElement ReadContext(string html) =>
        JsonSerializer.Deserialize<JsonElement>(ContextBlock().Match(html).Groups[1].Value);

    [GeneratedRegex("""<script type="application/json" id="landas-context">(.+?)</script>""")]
    private static partial Regex ContextBlock();

    private sealed record SignedIn(Guid? Id, string? UserName) : ICurrentUser
    {
        public bool IsSignedIn => true;
        public bool IsInRole(StaffRole role) => false;
        public Guid RequireId() => Id!.Value;
    }

    private sealed class OneWalker(Guid? id, WalkerChoices choices) : IWalkerChoices
    {
        public Task<WalkerChoices> GetAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(userId == id ? choices : WalkerChoices.None);
    }
}
