using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Walkers;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>A walker's own places and needs: create, read, update, delete, the limits, and keeping them private.</summary>
[TestFixture]
public class SavedJourneyTests : JourneyTest
{
    [Test]
    public async Task A_walker_saves_reads_changes_and_deletes_places_that_nobody_else_can_touch()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var neighbor = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);
        var other = await App.CreateBrowserForAsync(neighbor);
        var station = await Db.Stations.OrderBy(s => s.Slug).FirstAsync();

        // Act: bad forms.
        using var noSpot = await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "Nowhere"), ("Kind", "pin"));
        using var offMap = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Far away"), ("Kind", "pin"), ("Latitude", "51.5"), ("Longitude", "-0.12"));
        using var noName = await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "  "), ("Latitude", "14.57"), ("Longitude", "120.98"));
        using var badKind = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Odd"), ("Kind", "Not A Kind!"), ("Latitude", "14.57"), ("Longitude", "120.98"));

        // Assert
        foreach (var bad in new[] { noSpot, offMap, noName, badKind })
        {
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the form comes back with a message");
        }

        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.UserId == walker.Id), Is.False);

        // Act: save two places as home, one by typed numbers and one from a station.
        using var first = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Bahay ni Lola"), ("Latitude", "14.5764"), ("Longitude", "120.9840"), ("Kind", "pin"), ("UseAs", "home"));
        using var second = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Near the station"), ("StationSlug", station.Slug), ("Kind", "station"), ("UseAs", "home"));
        var list = await browser.GetStringAsync("/saved");

        // Assert
        Assert.That(first.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(second.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(list, Does.Contain("Bahay ni Lola").And.Contain("Near the station"));
        var places = await Db.SavedPlaces.Where(p => p.UserId == walker.Id).ToListAsync();
        Assert.That(places.Single(p => p.Name == "Near the station").Location.Y, Is.EqualTo(station.Location.Y).Within(1e-9));
        Assert.That(places.Single(p => p.Name == "Near the station").Shortcut, Is.EqualTo(PlaceShortcut.Home));
        Assert.That(places.Single(p => p.Name == "Bahay ni Lola").Shortcut, Is.Null, "only one place can be home");

        // Act: read one place.
        var lola = places.Single(p => p.Name == "Bahay ni Lola");
        var details = await browser.GetStringAsync($"/saved/details/{lola.Id}");

        // Assert
        Assert.That(details, Does.Contain("Bahay ni Lola"));

        // Act: someone else tries to read, change or remove it.
        using var otherDetails = await other.GetAsync($"/saved/details/{lola.Id}");
        using var otherEdit = await other.GetAsync($"/saved/edit/{lola.Id}");
        using var otherSave = await other.PostFormAsync("/saved/create", $"/saved/edit/{lola.Id}",
            ("Name", "Mine now"), ("Latitude", "14.5"), ("Longitude", "120.9"), ("RowVersion", Convert.ToBase64String(lola.RowVersion)));
        using var otherDelete = await other.PostFormAsync("/saved/create", $"/saved/delete/{lola.Id}", ("RowVersion", Convert.ToBase64String(lola.RowVersion)));

        // Assert
        Assert.That(new[] { otherDetails, otherEdit, otherSave, otherDelete }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Reload().SavedPlaces.SingleAsync(p => p.Id == lola.Id)).Name, Is.EqualTo("Bahay ni Lola"));
        Assert.That(await other.GetStringAsync("/saved"), Does.Not.Contain("Bahay ni Lola"));

        // Act: change it, then send the same old form again.
        var version = await HiddenAsync(browser, $"/saved/edit/{lola.Id}", "RowVersion");
        using var changed = await browser.PostFormAsync($"/saved/edit/{lola.Id}", $"/saved/edit/{lola.Id}",
            ("Name", "Bahay ni Lola sa Malate"), ("Latitude", "14.5770"), ("Longitude", "120.9841"), ("Kind", "pin"), ("UseAs", "work"),
            ("RowVersion", version));
        using var staleForm = await browser.PostFormAsync($"/saved/edit/{lola.Id}", $"/saved/edit/{lola.Id}",
            ("Name", "Old form"), ("Latitude", "14.5770"), ("Longitude", "120.9841"), ("Kind", "pin"), ("RowVersion", version));

        // Assert
        Assert.That(changed.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        var stored = await Reload().SavedPlaces.SingleAsync(p => p.Id == lola.Id);
        Assert.That((stored.Name, stored.Shortcut, stored.Location.X), Is.EqualTo(("Bahay ni Lola sa Malate", (PlaceShortcut?)PlaceShortcut.Work, 120.9841)));
        Assert.That(staleForm.Headers.Location!.ToString(), Is.EqualTo($"/saved/edit/{lola.Id}"), "sent back to the page with what is stored");
        Assert.That(stored.Name, Is.Not.EqualTo("Old form"));

        // Act: fill the list up to its limit, then try one more.
        var room = ISavedPlaceService.MaxPlaces - await Db.SavedPlaces.CountAsync(p => p.UserId == walker.Id) - 1;
        Db.SavedPlaces.AddRange(Enumerable.Range(0, room).Select(i => new SavedPlace
        {
            UserId = walker.Id, Name = $"Filler {i}", Location = GeoShapes.Point(120.98, 14.57),
            CreatedAt = App.Clock.GetUtcNow(), UpdatedAt = App.Clock.GetUtcNow()
        }));
        await Db.SaveChangesAsync();
        using var lastOne = await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "The last one"), ("Latitude", "14.57"), ("Longitude", "120.98"));
        using var oneTooMany = await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "One too many"), ("Latitude", "14.57"), ("Longitude", "120.98"));

        // Assert
        Assert.That(lastOne.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(oneTooMany.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.SavedPlaces.CountAsync(p => p.UserId == walker.Id), Is.EqualTo(ISavedPlaceService.MaxPlaces));
        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.Name == "One too many"), Is.False);

        // Act: delete it, with the page's own version.
        using var askDelete = await browser.GetAsync($"/saved/delete/{lola.Id}");
        using var deleted = await browser.PostFormAsync($"/saved/delete/{lola.Id}", $"/saved/delete/{lola.Id}",
            ("RowVersion", await HiddenAsync(browser, $"/saved/delete/{lola.Id}", "RowVersion")));

        // Assert
        Assert.That(askDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(await Reload().SavedPlaces.AnyAsync(p => p.Id == lola.Id), Is.False);
        Assert.That((await browser.GetAsync($"/saved/details/{lola.Id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_walker_makes_needs_uses_a_ready_made_set_changes_and_deletes_their_own()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);
        var other = await App.CreateBrowserForAsync(await AddWalkerAsync());
        (string, string)[] Fields(string name, string rise = "5", string speed = "1.0", string? stairs = "true") =>
            [("Name", name), ("Base", "Standard"), ("RiseCm", rise), ("WidthCm", "90"), ("KerbCm", "5"), ("SpeedMps", speed),
                ("StairsAllowed", stairs ?? "false"), ("MissingData", "Cautious")];

        // Act: bad forms.
        using var noName = await browser.PostFormAsync("/needs/create", "/needs/create", Fields(""));
        using var noSpeed = await browser.PostFormAsync("/needs/create", "/needs/create", Fields("Slow", speed: ""));
        using var steepHill = await browser.PostFormAsync("/needs/create", "/needs/create", Fields("Steep", rise: "500"));
        using var tooFast = await browser.PostFormAsync("/needs/create", "/needs/create", Fields("Racer", speed: "50"));

        // Assert
        foreach (var bad in new[] { noName, noSpeed, steepHill, tooFast })
        {
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the form comes back with a message");
        }

        Assert.That(await Db.WalkingProfiles.AnyAsync(p => p.UserId == walker.Id), Is.False);

        // Act: make a set and read it.
        using var created = await browser.PostFormAsync("/needs/create", "/needs/create", Fields("Short steps"));
        var mine = await Db.WalkingProfiles.SingleAsync(p => p.UserId == walker.Id);
        var details = await browser.GetStringAsync($"/needs/details/{mine.Id}");
        var index = await browser.GetStringAsync("/needs");

        // Assert
        Assert.That(created.Headers.Location!.ToString(), Is.EqualTo("/needs"));
        Assert.That((mine.MaxInclinePermille, mine.MinWidthCm, mine.MaxKerbMm, mine.SpeedMps, mine.IsActive, mine.MissingData),
            Is.EqualTo(((int?)50, (int?)90, (int?)50, 1.0, true, MissingDataChoice.Cautious)), "centimeters are stored as the map reads them");
        Assert.That(details, Does.Contain("Short steps"));
        Assert.That(index, Does.Contain("Short steps"));

        // Act: someone else tries to read, use, change and delete it.
        using var otherDetails = await other.GetAsync($"/needs/details/{mine.Id}");
        using var otherUse = await other.PostFormAsync("/needs", $"/needs/use/{mine.Id}");
        using var otherEdit = await other.PostFormAsync("/needs/create", $"/needs/edit/{mine.Id}",
            [.. Fields("Mine now"), ("RowVersion", Convert.ToBase64String(mine.RowVersion))]);
        using var otherDelete = await other.PostFormAsync("/needs", $"/needs/delete/{mine.Id}", ("RowVersion", Convert.ToBase64String(mine.RowVersion)));

        // Assert
        Assert.That(new[] { otherDetails, otherUse, otherEdit, otherDelete }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Reload().WalkingProfiles.SingleAsync(p => p.Id == mine.Id)).Name, Is.EqualTo("Short steps"));

        // Act: switch to a ready-made set, then back to the own one.
        using var ready = await browser.PostFormAsync("/needs", "/needs/ready/Wheelchair");
        var afterReady = await Reload().WalkingProfiles.SingleAsync(p => p.Id == mine.Id);
        using var useOwn = await browser.PostFormAsync("/needs", $"/needs/use/{mine.Id}");

        // Assert
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(afterReady.IsActive, Is.False, "a ready-made set takes over");
        Assert.That((await Reload().WalkingProfiles.SingleAsync(p => p.Id == mine.Id)).IsActive, Is.True);

        // Act: change it, then send the old form again.
        var version = await HiddenAsync(browser, $"/needs/edit/{mine.Id}", "RowVersion");
        using var changed = await browser.PostFormAsync($"/needs/edit/{mine.Id}", $"/needs/edit/{mine.Id}",
            [.. Fields("Short steps, no stairs", stairs: null), ("RowVersion", version)]);
        using var stale = await browser.PostFormAsync($"/needs/edit/{mine.Id}", $"/needs/edit/{mine.Id}",
            [.. Fields("Old form"), ("RowVersion", version)]);

        // Assert
        Assert.That(changed.Headers.Location!.ToString(), Is.EqualTo($"/needs/details/{mine.Id}"));
        var stored = await Reload().WalkingProfiles.SingleAsync(p => p.Id == mine.Id);
        Assert.That((stored.Name, stored.StairsAllowed), Is.EqualTo(("Short steps, no stairs", false)));
        Assert.That(stale.Headers.Location!.ToString(), Is.EqualTo($"/needs/edit/{mine.Id}"));

        // Act: fill the sets up to the limit, then try one more.
        for (var i = 1; i < IWalkingProfileService.MaxProfiles; i++)
        {
            using var more = await browser.PostFormAsync("/needs/create", "/needs/create", Fields($"Set {i}"));
            Assert.That(more.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using var oneTooMany = await browser.PostFormAsync("/needs/create", "/needs/create", Fields("One too many"));

        // Assert
        Assert.That(oneTooMany.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.WalkingProfiles.CountAsync(p => p.UserId == walker.Id), Is.EqualTo(IWalkingProfileService.MaxProfiles));

        // Act: delete the set in use.
        var active = await Db.WalkingProfiles.SingleAsync(p => p.UserId == walker.Id && p.IsActive);
        using var deleted = await browser.PostFormAsync($"/needs/delete/{active.Id}", $"/needs/delete/{active.Id}",
            ("RowVersion", await HiddenAsync(browser, $"/needs/delete/{active.Id}", "RowVersion")));

        // Assert
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/needs"));
        Assert.That(await Reload().WalkingProfiles.AnyAsync(p => p.Id == active.Id), Is.False);
        Assert.That(await Db.WalkingProfiles.AnyAsync(p => p.UserId == walker.Id && p.IsActive), Is.False, "the standard set is in use again");
    }
}
