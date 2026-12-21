using System.Net;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>Stations and buildings: what an admin keeps, what station staff say and what a walker then sees.</summary>
[TestFixture]
public class StationJourneyTests : JourneyTest
{
    [Test]
    public async Task An_admin_keeps_buildings_and_elevators_and_station_staff_tell_walkers_when_one_is_out_of_order()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var otherCity = await AddStaffAsync(StaffRole.VenueManager, Makati);
        using var boss = await App.CreateBrowserForAsync(admin);
        using var staff = await App.CreateBrowserForAsync(manager);
        using var away = await App.CreateBrowserForAsync(otherCity);
        using var walker = await App.CreateBrowserForAsync(await AddWalkerAsync());
        using var visitor = App.CreateBrowser();
        var slug = await Db.Stations.Where(s => s.AreaCode == Manila).OrderBy(s => s.Slug).Select(s => s.Slug).FirstAsync();
        (string, string)[] building = [("Name", "Journey mall"), ("OsmRef", "w9001"), ("Latitude", "14.5832"), ("Longitude", "120.9822")];

        // Act: bad building forms, then a good one.
        using var badRef = await boss.PostFormAsync("/venues/buildings/create", "/venues/buildings/create",
            [("Name", "Odd mall"), ("OsmRef", "402882918"), ("Latitude", "14.5"), ("Longitude", "120.9")]);
        using var offMap = await boss.PostFormAsync("/venues/buildings/create", "/venues/buildings/create",
            [("Name", "Far mall"), ("OsmRef", "w9002"), ("Latitude", "51.5"), ("Longitude", "-0.12")]);
        using var added = await boss.PostFormAsync("/venues/buildings/create", "/venues/buildings/create", building);
        var details = await FollowAsync(boss, added);
        var venue = await Db.Venues.SingleAsync(v => v.OsmRef == "w9001");

        // Assert
        Assert.That(new[] { badRef, offMap }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.Venues.AnyAsync(v => v.OsmRef == "w9002" || v.Name == "Odd mall"), Is.False);
        Assert.That(details, Does.Contain("The building is added.").And.Contain("Journey mall"));

        // Act: station staff may not add or delete buildings; the admin edits, and an old form is refused.
        using var staffCreate = await staff.GetAsync("/venues/buildings/create");
        using var staffDelete = await staff.PostFormAsync("/account/manage", $"/venues/buildings/delete/{venue.Id}", ("RowVersion", Convert.ToBase64String(venue.RowVersion)));
        var edit = $"/venues/buildings/edit/{venue.Id}";
        using var changed = await boss.PostFormAsync(edit, edit, [.. building, ("Hours", "8 AM to 8 PM"), ("RowVersion", Convert.ToBase64String(venue.RowVersion))]);
        using var stale = await boss.PostFormAsync(edit, edit, [.. building, ("Hours", "closed"), ("RowVersion", Convert.ToBase64String(venue.RowVersion))]);

        // Assert
        Assert.That(staffCreate.Headers.Location!.ToString(), Does.Contain("/error/403"));
        Assert.That(staffDelete.Headers.Location!.ToString(), Does.Contain("/error/403"));
        Assert.That(await Reload().Venues.AnyAsync(v => v.Id == venue.Id), Is.True);
        Assert.That(await FollowAsync(boss, changed), Does.Contain("8 AM to 8 PM"));
        Assert.That(stale.Headers.Location!.ToString(), Is.EqualTo(edit), "sent back to the page with what is stored now");
        Assert.That((await Reload().Venues.SingleAsync(v => v.Id == venue.Id)).HoursOverride, Is.EqualTo("8 AM to 8 PM"));

        // Act: delete the building.
        var current = await Reload().Venues.SingleAsync(v => v.Id == venue.Id);
        using var deleted = await boss.PostFormAsync($"/venues/buildings/delete/{venue.Id}", $"/venues/buildings/delete/{venue.Id}",
            ("RowVersion", Convert.ToBase64String(current.RowVersion)));

        // Assert
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/venues/buildings"));
        Assert.That(await Reload().Venues.AnyAsync(v => v.Id == venue.Id), Is.False);

        // Act: the admin adds two elevators to a station, renames one and removes the other.
        var add = $"/venues/stations/{slug}/add";
        using var noKind = await boss.PostFormAsync(add, add, ("Label", "No kind"));
        using var lift = await boss.PostFormAsync(add, add, ("Kind", "Elevator"), ("Label", "Platform 2 lift"));
        using var spare = await boss.PostFormAsync(add, add, ("Kind", "Elevator"), ("Label", "Spare lift"));
        var lifts = await Db.Facilities.Where(f => f.Station!.Slug == slug && f.Label != null && f.Label.EndsWith("lift")).ToListAsync();
        var (platform, extra) = (lifts.Single(f => f.Label == "Platform 2 lift"), lifts.Single(f => f.Label == "Spare lift"));
        var rename = $"/venues/facilities/edit/{platform.Id}";
        using var renamed = await boss.PostFormAsync(rename, rename, ("Kind", "Elevator"), ("Label", "Platform 2 elevator"), ("RowVersion", Convert.ToBase64String(platform.RowVersion)));
        using var removed = await boss.PostFormAsync($"/venues/facilities/delete/{extra.Id}", $"/venues/facilities/delete/{extra.Id}", ("RowVersion", Convert.ToBase64String(extra.RowVersion)));

        // Assert
        Assert.That(noKind.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(lift.Headers.Location!.ToString(), Is.EqualTo($"/venues/stations/{slug}"));
        Assert.That(platform.Key, Does.StartWith($"{slug}/elevator-"));
        Assert.That(renamed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Facilities.SingleAsync(f => f.Id == platform.Id)).Label, Is.EqualTo("Platform 2 elevator"));
        Assert.That(await Db.Facilities.AnyAsync(f => f.Id == extra.Id), Is.False);
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await staff.GetAsync($"/venues/facilities/edit/{platform.Id}")).Headers.Location!.ToString(), Does.Contain("/error/403"), "only an admin changes what a station has");

        // Act: station staff say the elevator is out of order, with days for the repair.
        var news = $"/venues/facilities/status/{platform.Id}";
        var today = PhilippineToday();
        using var wrongDays = await staff.PostFormAsync(news, news,
            ("Status", "not_working"), ("RepairsFrom", today.AddDays(9).ToString("yyyy-MM-dd")), ("RepairsUntil", today.AddDays(5).ToString("yyyy-MM-dd")));
        using var wrongCity = await away.PostFormAsync("/account/manage", news, ("Status", "not_working"), ("RowVersion", Convert.ToBase64String(platform.RowVersion)));
        var before = await StatusOfAsync(visitor, slug, platform.Key);
        using var saved = await staff.PostFormAsync(news, news,
            ("Status", "not_working"), ("RepairsFrom", today.AddDays(1).ToString("yyyy-MM-dd")), ("RepairsUntil", today.AddDays(5).ToString("yyyy-MM-dd")),
            ("RowVersion", await HiddenAsync(staff, news, "RowVersion")));
        var stationPage = await FollowAsync(staff, saved);
        var seen = await StatusOfAsync(visitor, slug, platform.Key);

        // Assert
        Assert.That(wrongDays.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(wrongCity.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(before.GetProperty("status").GetString(), Is.Not.EqualTo("out_of_order"), "nothing changed yet");
        Assert.That(stationPage, Does.Contain("Saved. Walkers see it now."));
        Assert.That(seen.GetProperty("status").GetString(), Is.EqualTo("out_of_order"));
        Assert.That(seen.GetProperty("source").GetString(), Is.EqualTo("venue_manager"));
        Assert.That(seen.GetProperty("plannedUntil").ValueKind, Is.Not.EqualTo(JsonValueKind.Null));
        Assert.That(seen.ToString(), Does.Not.Contain(manager.UserName!).And.Not.Contain(manager.Id.ToString()));

        // Act: a walker cannot open the staff pages; staff say it works again.
        using var walkerPage = await walker.GetAsync("/venues");
        using var walkerNews = await walker.GetAsync(news);
        using var working = await staff.PostFormAsync(news, news, ("Status", "working"), ("RowVersion", await HiddenAsync(staff, news, "RowVersion")));
        var fixedAgain = await StatusOfAsync(visitor, slug, platform.Key);

        // Assert
        Assert.That(walkerPage.Headers.Location!.ToString(), Does.Contain("/error/403"));
        Assert.That(walkerNews.Headers.Location!.ToString(), Does.Contain("/error/403"));
        Assert.That(fixedAgain.GetProperty("status").GetString(), Is.EqualTo("working"));
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == manager.Id).Select(a => a.Action).Distinct().ToListAsync(), Is.EqualTo(new[] { "facility.update" }));
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == admin.Id && a.Action.StartsWith("facility")).Select(a => a.Action).Distinct().ToListAsync(),
            Is.SupersetOf(new[] { "facility.add" }));
    }

    private static async Task<JsonElement> StatusOfAsync(HttpClient browser, string slug, string key)
    {
        var json = JsonDocument.Parse(await browser.GetStringAsync($"/api/stations/{slug}/status"));
        return json.RootElement.GetProperty("facilities").GetProperty(key[(key.IndexOf('/') + 1)..]).Clone();
    }

    private DateOnly PhilippineToday() => Landas.Web.Services.PhilippineTime.Today(App.Clock);
}
