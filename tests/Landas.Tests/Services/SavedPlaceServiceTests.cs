using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Walkers;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class SavedPlaceServiceTests : DatabaseTest
{
    private ISavedPlaceService Places => Get<ISavedPlaceService>();

    private static SavedPlaceInput Spot(string name, double latitude = 14.5764, double longitude = 120.984, PlaceShortcut? shortcut = null) =>
        new(name, null, null, latitude, longitude, null, shortcut);

    [Test]
    public async Task Create_saves_the_place_with_its_spot_for_that_person()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, new SavedPlaceInput("  Bahay ni Lola ", "Ermita, Manila", null, 14.5764, 120.984, null, null));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var row = await Reload().SavedPlaces.SingleAsync(p => p.Id == result.Value);
        Assert.That(row.UserId, Is.EqualTo(user.Id));
        Assert.That((row.Name, row.AreaName, row.Kind), Is.EqualTo(("Bahay ni Lola", "Ermita, Manila", "pin")));
        Assert.That((row.Location.Y, row.Location.X), Is.EqualTo((14.5764, 120.984)));
    }

    [Test]
    public async Task Create_without_a_spot_is_refused_on_the_spot_field()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, new SavedPlaceInput("No spot", null, null, null, null, null, null));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That(result.FieldErrors, Contains.Key("Latitude"));
    }

    [TestCase(0.0, 0.0)]
    [TestCase(51.5, -0.12)]
    [TestCase(14.5, 130.0)]
    [TestCase(3.9, 121.0)]
    public async Task Create_outside_the_philippines_is_refused(double latitude, double longitude)
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, Spot("Far away", latitude, longitude));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("saved_error_outside"));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task Create_without_a_name_is_refused(string name)
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, Spot(name));

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("Name"));
    }

    [Test]
    public async Task Create_with_a_name_over_200_characters_is_refused()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, Spot(new string('a', 201)));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("saved_error_name_long"));
    }

    [Test]
    public async Task Create_from_a_station_takes_the_spot_and_area_of_the_station()
    {
        // Arrange
        var user = await AddUserAsync();
        var station = await Db.Stations.Include(s => s.Area).Where(s => s.AreaCode != null).FirstAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, new SavedPlaceInput("Near work", null, null, null, null, station.Slug, null));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var row = await Reload().SavedPlaces.SingleAsync(p => p.Id == result.Value);
        Assert.That((row.Location.Y, row.Location.X), Is.EqualTo((station.Location.Y, station.Location.X)));
        Assert.That((row.Kind, row.AreaName), Is.EqualTo(("station", station.Area!.Name)));
    }

    [Test]
    public async Task Create_from_an_unknown_station_is_refused()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, new SavedPlaceInput("Nowhere", null, null, null, null, "no-such-station", null));

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("StationSlug"));
    }

    [Test]
    public async Task Create_stops_at_the_most_places_one_person_may_keep()
    {
        // Arrange
        var user = await AddUserAsync();
        var now = App.Clock.GetUtcNow();
        Db.SavedPlaces.AddRange(Enumerable.Range(0, ISavedPlaceService.MaxPlaces).Select(i => new SavedPlace
        {
            UserId = user.Id, Name = $"Place {i}", Location = GeoShapes.Point(121, 14.5), CreatedAt = now, UpdatedAt = now
        }));
        await Db.SaveChangesAsync();

        // Act
        var result = await Places.CreateAsync(user.Id, Spot("One too many"));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(result.MessageKey, Is.EqualTo("saved_error_too_many"));
    }

    [Test]
    public async Task A_new_home_takes_the_shortcut_from_the_old_one()
    {
        // Arrange
        var user = await AddUserAsync();
        var first = await Places.CreateAsync(user.Id, Spot("Old home", shortcut: PlaceShortcut.Home));
        var work = await Places.CreateAsync(user.Id, Spot("Office", shortcut: PlaceShortcut.Work));

        // Act
        var second = await Places.CreateAsync(user.Id, Spot("New home", shortcut: PlaceShortcut.Home));

        // Assert
        var rows = await Reload().SavedPlaces.Where(p => p.UserId == user.Id).ToDictionaryAsync(p => p.Id, p => p.Shortcut);
        Assert.That(rows[first.Value], Is.Null);
        Assert.That(rows[second.Value], Is.EqualTo(PlaceShortcut.Home));
        Assert.That(rows[work.Value], Is.EqualTo(PlaceShortcut.Work));
    }

    [Test]
    public async Task Moving_a_place_to_home_clears_the_other_home_when_editing()
    {
        // Arrange
        var user = await AddUserAsync();
        var home = await Places.CreateAsync(user.Id, Spot("Home", shortcut: PlaceShortcut.Home));
        var other = await Places.CreateAsync(user.Id, Spot("Other"));
        var otherRow = (await Places.GetAsync(user.Id, other.Value)).Value;

        // Act
        var result = await Places.UpdateAsync(user.Id, other.Value, Spot("Other", shortcut: PlaceShortcut.Home), otherRow.RowVersion);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        Assert.That((await Reload().SavedPlaces.SingleAsync(p => p.Id == home.Value)).Shortcut, Is.Null);
        Assert.That((await Db.SavedPlaces.SingleAsync(p => p.Id == other.Value)).Shortcut, Is.EqualTo(PlaceShortcut.Home));
    }

    [Test]
    public async Task Another_person_cannot_read_change_or_delete_a_place()
    {
        // Arrange
        var owner = await AddUserAsync();
        var stranger = await AddUserAsync();
        var id = (await Places.CreateAsync(owner.Id, Spot("Private"))).Value;
        var version = (await Places.GetAsync(owner.Id, id)).Value.RowVersion;

        // Act
        var read = await Places.GetAsync(stranger.Id, id);
        var update = await Places.UpdateAsync(stranger.Id, id, Spot("Taken"), version);
        var delete = await Places.DeleteAsync(stranger.Id, id, version);

        // Assert
        Assert.That((read.Error, update.Error, delete.Error), Is.EqualTo((ServiceError.NotFound, ServiceError.NotFound, ServiceError.NotFound)));
        var row = await Reload().SavedPlaces.SingleAsync(p => p.Id == id);
        Assert.That(row.Name, Is.EqualTo("Private"));
    }

    [Test]
    public async Task Update_with_an_old_row_version_says_it_was_changed_elsewhere()
    {
        // Arrange
        var user = await AddUserAsync();
        var id = (await Places.CreateAsync(user.Id, Spot("First name"))).Value;
        var oldVersion = (await Places.GetAsync(user.Id, id)).Value.RowVersion;
        await Places.UpdateAsync(user.Id, id, Spot("Second name"), oldVersion);

        // Act
        var result = await Places.UpdateAsync(user.Id, id, Spot("Third name"), oldVersion);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(result.MessageKey, Is.EqualTo("saved_error_changed"));
        Assert.That((await Reload().SavedPlaces.SingleAsync(p => p.Id == id)).Name, Is.EqualTo("Second name"));
    }

    [Test]
    public async Task Delete_removes_the_place_and_an_old_row_version_does_not()
    {
        // Arrange
        var user = await AddUserAsync();
        var id = (await Places.CreateAsync(user.Id, Spot("To delete"))).Value;
        var oldVersion = (await Places.GetAsync(user.Id, id)).Value.RowVersion;
        await Places.UpdateAsync(user.Id, id, Spot("Changed meanwhile"), oldVersion);

        // Act
        var stale = await Places.DeleteAsync(user.Id, id, oldVersion);
        var current = await Places.DeleteAsync(user.Id, id, (await Places.GetAsync(user.Id, id)).Value.RowVersion);

        // Assert
        Assert.That(stale.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(current.Succeeded, Is.True);
        Assert.That(await Reload().SavedPlaces.AnyAsync(p => p.Id == id), Is.False);
    }

    [Test]
    public async Task The_list_pages_filters_and_shows_only_the_persons_own_places()
    {
        // Arrange
        var user = await AddUserAsync();
        var stranger = await AddUserAsync();
        for (var i = 1; i <= 12; i++)
        {
            await Places.CreateAsync(user.Id, Spot($"Lugar {i}"));
        }

        await Places.CreateAsync(user.Id, Spot("Palengke"));
        await Places.CreateAsync(user.Id, Spot("Bahay", shortcut: PlaceShortcut.Home));
        await Places.CreateAsync(stranger.Id, Spot("Lugar ng iba"));

        // Act
        var first = await Places.ListAsync(user.Id, null, 1);
        var second = await Places.ListAsync(user.Id, null, 2);
        var beyond = await Places.ListAsync(user.Id, null, 99);
        var found = await Places.ListAsync(user.Id, "palen", 1);

        // Assert
        Assert.That((first.Total, first.PageCount, first.Others.Count), Is.EqualTo((13, 2, ISavedPlaceService.PageSize)));
        Assert.That(second.Others, Has.Count.EqualTo(3));
        Assert.That(beyond.Page, Is.EqualTo(2), "a page past the end shows the last page");
        Assert.That(first.Home?.Name, Is.EqualTo("Bahay"));
        Assert.That(first.Others.Concat(second.Others).Select(p => p.Name), Does.Not.Contain("Lugar ng iba").And.Not.Contain("Bahay"));
        Assert.That(found.Others.Select(p => p.Name), Is.EqualTo(new[] { "Palengke" }));
    }

    [Test]
    public async Task The_map_list_has_the_ids_kinds_and_shortcuts_the_map_expects()
    {
        // Arrange
        var user = await AddUserAsync();
        await Places.CreateAsync(user.Id, new SavedPlaceInput("Work", "Makati", "station", 14.55, 121.03, null, PlaceShortcut.Work));
        var now = App.Clock.GetUtcNow();
        Db.SavedPlaces.Add(new SavedPlace
        {
            UserId = user.Id, Name = "From search", Kind = "church", PlaceId = "n123", Location = GeoShapes.Point(121.0, 14.6), CreatedAt = now, UpdatedAt = now
        });
        await Db.SaveChangesAsync();

        // Act
        var list = await Places.ListForMapAsync(user.Id);

        // Assert
        Assert.That(list.Select(p => p.Shortcut), Is.EqualTo(new string?[] { "work", null }));
        var found = list.Single(p => p.Name == "From search");
        Assert.That((found.Id, found.Kind, found.Lon, found.Lat, found.Area), Is.EqualTo(("n123", "church", 121.0, 14.6, "")));
        Assert.That(list.Single(p => p.Name == "Work").Id, Does.StartWith("saved-"));
    }

    [Test]
    public async Task Importing_from_a_phone_adds_new_places_and_skips_known_or_outside_ones()
    {
        // Arrange
        var user = await AddUserAsync();
        await Places.CreateAsync(user.Id, Spot("Already here", 14.5, 121.0));
        await Places.CreateAsync(user.Id, Spot("My home", 14.6, 121.0, PlaceShortcut.Home));
        var onPhone = new List<DevicePlace>
        {
            new("Already here", null, "pin", "x1", 14.5, 121.0),
            new("New place", "Pasay", "park", "x2", 14.54, 121.0),
            new("Abroad", null, null, "x3", 40.0, -74.0)
        };

        // Act
        var added = await Places.ImportAsync(user.Id, onPhone, new DevicePlace("Phone home", null, null, "x4", 14.7, 121.0), new DevicePlace("Phone work", null, null, "x5", 14.8, 121.0));

        // Assert
        Assert.That(added, Is.EqualTo(3));
        var rows = await Reload().SavedPlaces.Where(p => p.UserId == user.Id).ToListAsync();
        Assert.That(rows.Single(p => p.Name == "My home").Shortcut, Is.EqualTo(PlaceShortcut.Home));
        Assert.That(rows.Single(p => p.Name == "Phone home").Shortcut, Is.Null, "the account already has a home");
        Assert.That(rows.Single(p => p.Name == "Phone work").Shortcut, Is.EqualTo(PlaceShortcut.Work));
        Assert.That(rows.Single(p => p.Name == "New place").PlaceId, Is.EqualTo("x2"));
        Assert.That(rows.Any(p => p.Name == "Abroad"), Is.False);
    }
}
