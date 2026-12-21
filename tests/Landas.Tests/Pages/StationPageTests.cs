using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Pages;

public class StationPageTests : DatabaseTest
{
    private const string Manila = "1380600000";
    private const string Makati = "1380300000";

    [Test]
    public async Task StationStatus_is_open_to_everyone_and_a_walker_can_add_news()
    {
        // Arrange
        var walker = await AddUserAsync();
        walker.CreatedAt = App.Clock.GetUtcNow().AddDays(-2);
        await Db.SaveChangesAsync();
        using var browser = await App.SignInAsync(walker.UserName!, Password);
        using var visitor = App.CreateBrowser();

        // Act
        using var said = await browser.SendJsonAsync(
            HttpMethod.Post, "/api/stations/lrt1-balintawak/facilities/elevator-1/report", new { status = "out_of_order" });
        var status = await visitor.GetStringAsync("/api/stations/lrt1-balintawak/status");
        using var unknown = await visitor.GetAsync("/api/stations/nowhere/status");

        // Assert
        Assert.That(said.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(status, Does.Contain("\"elevator-1\":{").And.Contain("\"status\":\"out_of_order\"").And.Contain("\"source\":\"walker\""));
        Assert.That(status, Does.Not.Contain(walker.UserName!).And.Not.Contain(walker.Id.ToString()));
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task StaffNews_is_saved_and_the_station_page_shows_it()
    {
        // Arrange
        using var browser = await SignInAsync(StaffRole.VenueManager, Manila);
        var elevator = await Db.Facilities.AsNoTracking().OrderBy(f => f.Key)
            .FirstAsync(f => f.Kind == FacilityKind.Elevator && f.Station!.AreaCode == Manila);
        var form = $"/venues/facilities/status/{elevator.Id}";

        // Act
        using var saved = await browser.PostFormAsync(form, form, ("Status", "working"), ("RowVersion", Convert.ToBase64String(elevator.RowVersion)));
        var station = await browser.GetStringAsync(saved.Headers.Location!);

        // Assert
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(station, Does.Contain("Saved. Walkers see it now.").And.Contain("Working"));
    }

    [Test]
    public async Task StaffNews_with_days_the_wrong_way_round_comes_back_with_a_message()
    {
        // Arrange
        using var browser = await SignInAsync(StaffRole.VenueManager, Manila);
        var id = await Db.Facilities.Where(f => f.Station!.AreaCode == Manila).Select(f => f.Id).FirstAsync();
        var today = App.Clock.GetUtcNow();

        // Act
        using var response = await browser.PostFormAsync($"/venues/facilities/status/{id}", $"/venues/facilities/status/{id}",
            ("RepairsFrom", $"{today.AddDays(9):yyyy-MM-dd}"), ("RepairsUntil", $"{today.AddDays(5):yyyy-MM-dd}"));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Pick an end after the start, within a year."));
    }

    [Test]
    public async Task StationPages_are_closed_to_other_cities_and_to_walkers()
    {
        // Arrange
        var walker = await AddUserAsync();
        using var walkerBrowser = await App.SignInAsync(walker.UserName!, Password);
        using var otherCity = await SignInAsync(StaffRole.VenueManager, Makati);
        var station = await Db.Stations.Where(s => s.AreaCode == Manila).Select(s => s.Slug).FirstAsync();

        // Act
        using var walkerAnswer = await walkerBrowser.GetAsync("/venues");
        using var otherAnswer = await otherCity.GetAsync($"/venues/stations/{station}");
        using var adminPage = await otherCity.GetAsync("/venues/buildings/create");

        // Assert
        Assert.That(walkerAnswer.Headers.Location!.AbsolutePath, Is.EqualTo("/error/403"));
        Assert.That(otherAnswer.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(adminPage.Headers.Location!.AbsolutePath, Is.EqualTo("/error/403"));
    }

    [Test]
    public async Task A_made_up_station_offers_no_page_on_the_map()
    {
        // Arrange
        using var browser = await SignInAsync(StaffRole.Admin, null);
        var area = new Area { Code = "9900000077", Name = "Made up", IsDemo = true };
        var station = new Station
        {
            Slug = $"demo-{Guid.NewGuid():N}"[..12], Line = "demo", LineName = "Demo line", Name = "Demo station",
            Location = GeoShapes.Point(120.986, 14.573), Area = area
        };
        Db.Stations.Add(station);
        await Db.SaveChangesAsync();

        // Act
        var madeUp = await browser.GetStringAsync($"/venues/stations/{station.Slug}");
        var real = await browser.GetStringAsync("/venues/stations/lrt1-balintawak");

        // Assert
        Assert.That(madeUp, Does.Contain("Demo station").And.Not.Contain($"href=\"/station/{station.Slug}\""));
        Assert.That(real, Does.Contain("href=\"/station/lrt1-balintawak\""));
    }

    [Test]
    public async Task A_building_can_be_added_changed_and_deleted_by_an_admin()
    {
        // Arrange
        using var browser = await SignInAsync(StaffRole.Admin, null);
        (string, string)[] fields = [("Name", "Page mall"), ("OsmRef", "w77"), ("Latitude", "14.5832"), ("Longitude", "120.9822")];

        // Act and assert: add
        using var added = await browser.PostFormAsync("/venues/buildings/create", "/venues/buildings/create", fields);
        var page = added.Headers.Location!.ToString();
        Assert.That(await browser.GetStringAsync(page), Does.Contain("The building is added.").And.Contain("Page mall"));

        // Change
        var row = await Db.Venues.AsNoTracking().SingleAsync(v => v.OsmRef == "w77");
        var edit = $"/venues/buildings/edit/{row.Id}";
        using var changed = await browser.PostFormAsync(
            edit, edit, [.. fields, ("Hours", "8 AM to 8 PM"), ("RowVersion", Convert.ToBase64String(row.RowVersion))]);
        Assert.That(await browser.GetStringAsync(changed.Headers.Location!), Does.Contain("8 AM to 8 PM"));

        // Delete
        var delete = $"/venues/buildings/delete/{row.Id}";
        Assert.That(await browser.GetStringAsync(delete), Does.Contain("Delete Page mall?"));
        row = await Db.Venues.AsNoTracking().SingleAsync(v => v.OsmRef == "w77");
        using var deleted = await browser.PostFormAsync(delete, delete, ("RowVersion", Convert.ToBase64String(row.RowVersion)));
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/venues/buildings"));
        Assert.That(await Db.Venues.AnyAsync(v => v.OsmRef == "w77"), Is.False);
    }

    [Test]
    public async Task A_building_form_with_mistakes_says_what_to_fix()
    {
        // Arrange
        using var browser = await SignInAsync(StaffRole.Admin, null);

        // Act
        using var response = await browser.PostFormAsync("/venues/buildings/create", "/venues/buildings/create", ("OsmRef", "402882918"));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Start with n, w or r, then the number."));
        Assert.That(html, Does.Not.Contain("venue_error_").And.Not.Contain("form_error_"));
    }

    private async Task<HttpClient> SignInAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        return await App.SignInAsync(user.UserName!, Password);
    }
}
