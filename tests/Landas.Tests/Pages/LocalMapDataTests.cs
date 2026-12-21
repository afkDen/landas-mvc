using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Landas.Web.Services.Mapathons;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Pages;

/// <summary>The app with its own copy of the map data. These pages need no database.</summary>
public class LocalMapDataTests
{
    private const string Tiles = "/map-data/data/v202612211200/basemap.pmtiles.gz.parts/0.gz";
    private string _root = "";

    [SetUp]
    public void MakeFolder()
    {
        _root = Directory.CreateTempSubdirectory("landas-map-").FullName;
        Write("secret.json", """{"password":"not for the web"}""");
        Write("map-data/latest.json", """{"format":"landas-latest","path":"data/v202612211200/"}""");
        Write("map-data/data/v202612211200/basemap.pmtiles.gz.parts/0.gz", "0123456789");
        Write("map-data/data/v202612211200/coverage.json", """
            {"format":"landas-coverage","version":1,"extract_date":"2026-12-20",
             "cities":{"columns":["id","name","tier","bbox","level","checked","region"],"rows":[
               ["r103716","Makati",1,[120.99,14.52,121.05,14.57],"well",0.91,"Metro Manila"]]}}
            """);
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(_root, recursive: true);

    private void Write(string name, string text)
    {
        var file = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, new UTF8Encoding(false));
    }

    private static WebApplicationFactory<Program> AppWith(string folder) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Testing");
            host.UseSetting("MapData:Folder", folder);
        });

    private WebApplicationFactory<Program> AppWithMap() => AppWith(Path.Combine(_root, "map-data"));

    private static HttpClient BrowserOf(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [Test]
    public async Task A_file_of_a_version_is_served_and_may_be_kept_but_the_pointer_is_asked_for_again()
    {
        // Arrange
        using var app = AppWithMap();
        using var browser = BrowserOf(app);

        // Act
        using var tiles = await browser.GetAsync(Tiles);
        using var pointer = await browser.GetAsync("/map-data/latest.json");

        // Assert
        Assert.That(await tiles.Content.ReadAsStringAsync(), Is.EqualTo("0123456789"));
        Assert.That(tiles.Content.Headers.ContentEncoding, Is.Empty, "the bytes go out as they are");
        Assert.That(tiles.Headers.CacheControl!.ToString(), Does.Contain("max-age=31536000").And.Contain("immutable"));
        Assert.That(pointer.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/json"));
        Assert.That(pointer.Headers.CacheControl!.NoCache, Is.True);
    }

    [Test]
    public async Task A_part_of_a_file_is_served_alone()
    {
        // Arrange
        using var app = AppWithMap();
        using var browser = BrowserOf(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, Tiles);
        request.Headers.Range = new RangeHeaderValue(2, 4);

        // Act
        using var response = await browser.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("234"));
        Assert.That(response.Content.Headers.ContentRange!.ToString(), Is.EqualTo("bytes 2-4/10"));
    }

    /// <summary>The paths are what the server sees after decoding: %2e is a point, %5c a backslash.</summary>
    [TestCase("/map-data/../secret.json")]
    [TestCase("/map-data/data/../../secret.json")]
    [TestCase("/map-data/..\\secret.json")]
    [TestCase("/map-data//../secret.json")]
    public async Task A_path_that_leaves_the_folder_is_refused(string path)
    {
        // Arrange
        using var app = AppWithMap();

        // Act
        var answer = await app.Server.SendAsync(context =>
        {
            context.Request.Method = "GET";
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("localhost");
            context.Request.Path = path;
        });

        // Assert
        using var body = new StreamReader(answer.Response.Body);
        Assert.That(answer.Response.StatusCode, Is.EqualTo(404));
        Assert.That(await body.ReadToEndAsync(), Does.Not.Contain("not for the web"));
    }

    [Test]
    public async Task Without_the_folder_nothing_is_served_and_the_published_map_stays_allowed()
    {
        // Arrange
        using var app = AppWith(Path.Combine(_root, "nothing-here"));
        using var browser = BrowserOf(app);

        // Act
        using var pointer = await browser.GetAsync("/map-data/latest.json");

        // Assert
        Assert.That(pointer.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(pointer.Headers.GetValues("Content-Security-Policy").Single(), Does.Contain("connect-src 'self' https://"));
    }

    [Test]
    public async Task With_the_folder_the_app_asks_no_other_address_for_the_map_or_the_coverage_list()
    {
        // Arrange
        using var app = AppWithMap();
        using var browser = BrowserOf(app);
        using var scope = app.Services.CreateScope();

        // Act
        using var pointer = await browser.GetAsync("/map-data/latest.json");
        var coverage = await scope.ServiceProvider.GetRequiredService<ICoverageService>().GetAsync();

        // Assert
        Assert.That(pointer.Headers.GetValues("Content-Security-Policy").Single(), Does.Contain("connect-src 'self';").And.Not.Contain("https://"));
        Assert.That(coverage!.Areas.Single().Name, Is.EqualTo("Makati"));
    }

    /// <summary>Small maps sit on ordinary pages too, such as the console, so no page may leave this out.</summary>
    [TestCase("/privacy")]
    [TestCase("/offline")]
    public async Task With_the_folder_every_page_says_once_where_the_map_is(string page)
    {
        // Arrange
        using var app = AppWithMap();
        using var browser = BrowserOf(app);

        // Act
        var html = await browser.GetStringAsync(page);

        // Assert
        Assert.That(html.Split("<meta name=\"landas-map-data\" content=\"/map-data\"").Length - 1, Is.EqualTo(1));
    }
}
