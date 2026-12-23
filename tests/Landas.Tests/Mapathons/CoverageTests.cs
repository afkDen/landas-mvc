using System.Net;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Map;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Landas.Tests.Mapathons;

public class CoverageTests
{
    private const string File = """
        {"format":"landas-coverage","version":1,"extract_date":"2026-12-12",
         "cities":{"columns":["id","name","tier","bbox","level","checked","region"],"rows":[
           ["r106569","Quezon City",1,[120.98,14.58,121.13,14.77],"partly",0.44,"Metro Manila"],
           ["r103716","Makati",1,[120.99,14.52,121.05,14.57],"well",0.91,"Metro Manila"],
           ["r113858","Parañaque",1,[120.90,14.50,121.03,14.56],"not",0.34,"Metro Manila"],
           ["r12455830","Cebu City",2,[123.75,10.24,123.93,10.49],"not",0.28,"Central Visayas"],
           ["r1","Somewhere",3,[1,2,3,4],"unknown",0.1,"Nowhere"],
           ["w77","A clinic",3,[1,2,3,4],"well",0.9,"Nowhere"]]},
         "barangays":{"columns":[],"rows":[]}}
        """;

    [Test]
    public void The_file_is_read_with_levels_shares_and_the_date()
    {
        // Act
        var index = CoverageIndex.Parse(File);

        // Assert
        Assert.That(index.ExtractDate, Is.EqualTo("2026-12-12"));
        Assert.That(index.Areas.Select(a => a.Name), Is.EquivalentTo(new[] { "Quezon City", "Makati", "Parañaque", "Cebu City" }));
        Assert.That(index.Areas.Single(a => a.Name == "Makati"), Is.EqualTo(new CoverageArea("r103716", "Makati", "Metro Manila", "well", 0.91)));
    }

    [Test]
    public void Rows_with_an_unknown_level_and_facilities_without_a_place_code_are_skipped()
    {
        // Act
        var index = CoverageIndex.Parse(File);

        // Assert
        Assert.That(index.Areas.Select(a => a.Id), Does.Not.Contain("r1").And.Not.Contain("w77"));
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("""{"format":"something-else","cities":{"columns":[],"rows":[]}}""")]
    [TestCase("""{"format":"landas-coverage"}""")]
    [TestCase("""{"format":"landas-coverage","cities":{"columns":["id"],"rows":[]}}""")]
    public void Anything_else_is_refused_as_a_file_that_cannot_be_read(string json)
    {
        // Act and assert
        Assert.Throws<FormatException>(() => CoverageIndex.Parse(json));
    }

    [Test]
    public void Search_ignores_capitals_and_accents_and_lists_checked_cities_first()
    {
        // Act
        var index = CoverageIndex.Parse(File);

        // Assert
        Assert.That(index.Search("paranaque", 1).Items.Select(a => a.Name), Is.EqualTo(new[] { "Parañaque" }));
        Assert.That(index.Search("CENTRAL", 1).Items.Select(a => a.Name), Is.EqualTo(new[] { "Cebu City" }), "the region counts too");
        Assert.That(index.Search(null, 1).Items.Select(a => a.Name), Is.EqualTo(new[] { "Makati", "Quezon City", "Cebu City", "Parañaque" }));
        Assert.That(index.Search("nothing like this", 1).Items, Is.Empty);
    }

    [Test]
    public void A_long_list_is_cut_into_pages_and_a_page_past_the_end_shows_the_last()
    {
        // Arrange
        var rows = string.Join(",", Enumerable.Range(1, 25).Select(i => $"[\"r{i}\",\"Town {i:00}\",3,[1,2,3,4],\"partly\",0.5,\"Region\"]"));
        var index = CoverageIndex.Parse(
            "{\"format\":\"landas-coverage\",\"cities\":{\"columns\":[\"id\",\"name\",\"tier\",\"bbox\",\"level\",\"checked\",\"region\"],\"rows\":[" + rows + "]}}");

        // Act
        var last = index.Search(null, 99);

        // Assert
        Assert.That(last.PageCount, Is.EqualTo(3));
        Assert.That(last.Page, Is.EqualTo(3));
        Assert.That(last.Items, Has.Count.EqualTo(5));
        Assert.That(index.Search(null, 0).Page, Is.EqualTo(1));
    }

    private sealed class FakeServer(Func<Uri, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<HttpResponseMessage>(cancellationToken);
            }

            Asked.Add(request.RequestUri!.ToString());
            var (status, body) = answer(request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private static LocalMapData NoLocalMap() =>
        new(Options.Create(new MapDataOptions { Folder = "" }), new HostingEnvironment { ContentRootPath = "." });

    private static CoverageService ServiceFor(FakeServer server, string root = "https://data.test/landas") => new(
        new HttpClient(server), new MemoryCache(new MemoryCacheOptions()),
        Options.Create(new CoverageOptions { DataRoot = root }), NoLocalMap(), NullLogger<CoverageService>.Instance);

    [Test]
    public async Task The_folder_named_by_the_pointer_is_used_and_the_answer_is_kept()
    {
        // Arrange
        var server = new FakeServer(uri => uri.AbsolutePath.EndsWith("latest.json")
            ? (HttpStatusCode.OK, """{"format":"landas-latest","path":"v2026-12-12"}""")
            : (HttpStatusCode.OK, File));
        var service = ServiceFor(server);

        // Act
        var first = await service.GetAsync();
        var second = await service.GetAsync();

        // Assert
        Assert.That(first!.Areas, Has.Count.EqualTo(4));
        Assert.That(second, Is.SameAs(first));
        Assert.That(server.Asked, Is.EqualTo(new[] { "https://data.test/landas/latest.json", "https://data.test/landas/v2026-12-12/coverage.json" }));
    }

    [Test]
    public async Task Without_a_pointer_the_file_next_to_it_is_used()
    {
        // Arrange
        var server = new FakeServer(uri => uri.AbsolutePath.EndsWith("latest.json") ? (HttpStatusCode.NotFound, "") : (HttpStatusCode.OK, File));

        // Act
        var index = await ServiceFor(server, "https://data.test/landas/").GetAsync();

        // Assert
        Assert.That(index, Is.Not.Null);
        Assert.That(server.Asked.Last(), Is.EqualTo("https://data.test/landas/coverage.json"));
    }

    [Test]
    public async Task A_cancelled_request_does_not_hide_coverage_from_the_next_visitor()
    {
        // Arrange
        var server = new FakeServer(uri => uri.AbsolutePath.EndsWith("latest.json") ? (HttpStatusCode.NotFound, "") : (HttpStatusCode.OK, File));
        var service = ServiceFor(server);
        using var request = new CancellationTokenSource();
        request.Cancel();

        // Act
        var first = await service.GetAsync(request.Token);
        var second = await service.GetAsync();

        // Assert
        Assert.That(first, Is.Null);
        Assert.That(second, Is.Not.Null);
    }

    [TestCase(HttpStatusCode.InternalServerError, "")]
    [TestCase(HttpStatusCode.OK, "<html>not the file</html>")]
    public async Task A_server_that_fails_or_sends_something_else_gives_nothing_and_is_not_asked_again_at_once(HttpStatusCode status, string body)
    {
        // Arrange
        var server = new FakeServer(_ => (status, body));
        var service = ServiceFor(server);

        // Act
        var first = await service.GetAsync();
        var asked = server.Asked.Count;
        var second = await service.GetAsync();

        // Assert
        Assert.That(first, Is.Null);
        Assert.That(second, Is.Null);
        Assert.That(server.Asked, Has.Count.EqualTo(asked));
    }

    [Test]
    public async Task With_no_address_set_nothing_is_fetched()
    {
        // Arrange
        var server = new FakeServer(_ => (HttpStatusCode.OK, File));

        // Act
        var index = await ServiceFor(server, "  ").GetAsync();

        // Assert
        Assert.That(index, Is.Null);
        Assert.That(server.Asked, Is.Empty);
    }
}
