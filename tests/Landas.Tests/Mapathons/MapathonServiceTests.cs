using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Mapathons;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Mapathons;

public class MapathonServiceTests : MapathonTest
{
    private DateOnly Today => PhilippineTime.Today(App.Clock);

    private NewMapathon Input(string name = "Malate walk", int? days = 14, MapathonPlace? place = null, string? streets = null) =>
        new(name, null, Today.AddDays(days ?? 14), place ?? MalatePlace(), streets ?? MalateStreets.Json(3));

    [Test]
    public async Task An_organizer_makes_a_mapathon_with_its_streets_and_it_is_recorded()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input());

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var saved = await Reload().Mapathons.Include(m => m.Tasks).SingleAsync(m => m.Id == result.Value);
        Assert.That(saved.OrganizerId, Is.EqualTo(organizer.Id));
        Assert.That(saved.AreaCode, Is.EqualTo(Malate));
        Assert.That(saved.Tasks.Select(t => t.Status), Is.All.EqualTo(StreetTaskStatus.Open));
        Assert.That(saved.Tasks.Select(t => t.StreetKey), Is.EquivalentTo(MalateStreets.All.Take(3).Select(s => s.Key)));
        Assert.That(saved.EndsAt, Is.GreaterThan(App.Clock.GetUtcNow().AddDays(13)));
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.Action == "mapathon.create" && a.Target == $"mapathon:{saved.Id}" && a.ActorId == organizer.Id), Is.True);
    }

    [Test]
    public async Task A_walker_cannot_make_a_mapathon()
    {
        // Arrange
        var walker = await AddUserAsync();

        // Act
        var result = await Mapathons.CreateAsync(walker.Id, Input("Not allowed"));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Not allowed"), Is.False);
    }

    [Test]
    public async Task An_organizer_of_another_city_cannot_make_one_here()
    {
        // Arrange
        var elsewhere = await AddStaffAsync(StaffRole.Organizer, Cebu);

        // Act
        var result = await Mapathons.CreateAsync(elsewhere.Id, Input("Wrong city"));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Wrong city"), Is.False);
    }

    [Test]
    public async Task A_role_in_the_city_above_covers_the_place_inside_it()
    {
        // Arrange
        var cityOrganizer = await AddStaffAsync(StaffRole.Organizer, Manila);

        // Act
        var result = await Mapathons.CreateAsync(cityOrganizer.Id, Input("City walk"));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
    }

    [Test]
    public async Task A_moderator_is_not_an_organizer()
    {
        // Arrange
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);

        // Act
        var result = await Mapathons.CreateAsync(moderator.Id, Input("Wrong role"));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
    }

    [TestCase("")]
    [TestCase("  ab ")]
    public async Task A_name_needs_three_letters(string name)
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input(name));

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("Name"));
    }

    [TestCase(-1)]
    [TestCase(90)]
    public async Task The_last_day_is_today_or_up_to_89_days_away(int days)
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input(days: days));

        // Assert
        Assert.That(result.FieldErrors["LastDay"], Is.EqualTo("mapathon_error_day"));
    }

    [Test]
    public async Task Today_is_a_good_last_day_and_the_mapathon_stays_open_until_the_day_ends()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input(days: 0));

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That((await Mapathons.GetAsync(result.Value, null))!.IsEnded, Is.False);
    }

    [Test]
    public async Task An_area_drawn_outside_the_chosen_place_is_refused()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var inCebu = new MapathonPlace(Malate, """{"type":"Polygon","coordinates":[[[123.89,10.29],[123.893,10.29],[123.893,10.293],[123.89,10.293]]]}""", null, null, null, null);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input(place: inCebu));

        // Assert
        Assert.That(result.FieldErrors["Shape"], Is.EqualTo("mapathon_error_shape_elsewhere"));
    }

    [Test]
    public async Task A_drawn_polygon_is_used_as_the_area()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var drawn = new MapathonPlace(Malate, """{"type":"Polygon","coordinates":[[[120.983,14.5695],[120.987,14.5695],[120.987,14.573],[120.983,14.573]]]}""", null, null, null, null);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input(place: drawn));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
    }

    [Test]
    public async Task Nothing_drawn_uses_a_small_place_but_a_whole_city_must_be_narrowed_down()
    {
        // Arrange: Test Malate is small; Manila is far too big to walk.
        var organizer = await AddStaffAsync(StaffRole.Organizer, Manila);
        var wholeSmallPlace = new MapathonPlace(Malate, null, null, null, null, null);
        var wholeCity = new MapathonPlace(Manila, null, null, null, null, null);

        // Act
        var small = await Mapathons.CheckPlaceAsync(organizer.Id, wholeSmallPlace);
        var big = await Mapathons.CheckPlaceAsync(organizer.Id, wholeCity);

        // Assert
        Assert.That(small.Succeeded, Is.True);
        Assert.That(big.FieldErrors["Shape"], Is.EqualTo("mapathon_error_shape_draw"));
    }

    [Test]
    public async Task A_region_or_an_unknown_place_cannot_be_picked()
    {
        // Arrange
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        // Act
        var region = await Mapathons.CheckPlaceAsync(admin.Id, MalatePlace("1300000000"));
        var unknown = await Mapathons.CheckPlaceAsync(admin.Id, MalatePlace("0000000000"));

        // Assert
        Assert.That(region.FieldErrors["AreaCode"], Is.EqualTo("mapathon_error_area_pick"));
        Assert.That(unknown.FieldErrors["AreaCode"], Is.EqualTo("mapathon_error_area_pick"));
    }

    [Test]
    public async Task A_street_list_with_a_street_outside_the_area_stores_nothing()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var far = """[{"key":"w1:0-1","name":"Far","line":[[121.2,14.9],[121.201,14.9]]}]""";

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input("Far streets", streets: far));

        // Assert
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo("mapathon_error_streets_outside"));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Far streets"), Is.False);
    }

    [Test]
    public async Task Words_are_cleaned_before_they_are_stored()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, Input("  Malate\u202e   walk \n") with { Description = "  Streets \u200b around   Mabini.  " });

        // Assert
        var saved = await Reload().Mapathons.SingleAsync(m => m.Id == result.Value);
        Assert.That(saved.Name, Is.EqualTo("Malate walk"));
        Assert.That(saved.Description, Is.EqualTo("Streets around Mabini."));
    }

    [Test]
    public async Task The_organizer_changes_the_name_and_last_day_and_it_is_recorded()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer);
        var current = (await Mapathons.GetAsync(id, organizer.Id))!;

        // Act
        var result = await Mapathons.UpdateAsync(organizer.Id, id, new MapathonChanges("Malate Saturday", "Bring water.", Today.AddDays(20), current.RowVersion));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var saved = await Reload().Mapathons.SingleAsync(m => m.Id == id);
        Assert.That(saved.Name, Is.EqualTo("Malate Saturday"));
        Assert.That(saved.Description, Is.EqualTo("Bring water."));
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.Action == "mapathon.edit" && a.Target == $"mapathon:{id}"), Is.True);
    }

    [Test]
    public async Task Another_organizer_cannot_change_close_or_delete_it_but_an_admin_can()
    {
        // Arrange
        var owner = await AddStaffAsync(StaffRole.Organizer, Malate);
        var neighbour = await AddStaffAsync(StaffRole.Organizer, Malate);
        var walker = await AddUserAsync();
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var id = await AddMapathonAsync(owner);
        var version = (await Mapathons.GetAsync(id, owner.Id))!.RowVersion;
        var change = new MapathonChanges("Taken over", null, Today.AddDays(5), version);

        // Act and assert
        foreach (var other in new[] { neighbour, walker })
        {
            Assert.That((await Mapathons.UpdateAsync(other.Id, id, change)).Error, Is.EqualTo(ServiceError.Forbidden));
            Assert.That((await Mapathons.CloseAsync(other.Id, id, version)).Error, Is.EqualTo(ServiceError.Forbidden));
            Assert.That((await Mapathons.DeleteAsync(other.Id, id, version)).Error, Is.EqualTo(ServiceError.Forbidden));
        }

        Assert.That((await Reload().Mapathons.SingleAsync(m => m.Id == id)).Name, Is.EqualTo("Malate walk"));
        Assert.That((await Mapathons.UpdateAsync(admin.Id, id, change)).Succeeded, Is.True);
    }

    [Test]
    public async Task An_organizer_who_lost_the_role_can_no_longer_change_their_mapathon()
    {
        // Arrange
        var owner = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(owner);
        var grant = await Db.RoleGrants.SingleAsync(g => g.UserId == owner.Id);
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        await Get<Landas.Web.Services.Accounts.IRoleGrantService>().RevokeAsync(admin.Id, grant.Id);

        // Act
        var result = await Mapathons.CloseAsync(owner.Id, id, (await Mapathons.GetAsync(id, null))!.RowVersion);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
    }

    [Test]
    public async Task Saving_a_page_that_is_out_of_date_asks_to_open_it_again()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer);
        var shown = (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion;
        await Mapathons.UpdateAsync(organizer.Id, id, new MapathonChanges("First change", null, Today.AddDays(9), shown));

        // Act: the second person still holds the old page.
        var late = await Mapathons.UpdateAsync(organizer.Id, id, new MapathonChanges("Second change", null, Today.AddDays(9), shown));
        var lateDelete = await Mapathons.DeleteAsync(organizer.Id, id, shown);

        // Assert
        Assert.That(late.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(late.MessageKey, Is.EqualTo("mapathon_error_changed"));
        Assert.That(lateDelete.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That((await Reload().Mapathons.SingleAsync(m => m.Id == id)).Name, Is.EqualTo("First change"));
    }

    [Test]
    public async Task Closing_ends_it_now_keeps_the_answers_and_cannot_be_done_twice()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var walker = await AddUserAsync();
        var id = await AddMapathonAsync(organizer);
        await CheckAsync(walker, await TaskIdAsync(id));
        var version = (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion;

        // Act
        var closed = await Mapathons.CloseAsync(organizer.Id, id, version);
        var again = await Mapathons.CloseAsync(organizer.Id, id, (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion);

        // Assert
        var details = (await Mapathons.GetAsync(id, null))!;
        Assert.That(closed.Succeeded, Is.True);
        Assert.That(details.IsEnded, Is.True);
        Assert.That(details.Counts.One, Is.EqualTo(1));
        Assert.That(again.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(await Db.ActivityLogs.CountAsync(a => a.Action == "mapathon.close" && a.Target == $"mapathon:{id}"), Is.EqualTo(1));
    }

    [Test]
    public async Task Deleting_removes_the_mapathon_its_streets_and_answers()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var walker = await AddUserAsync();
        var id = await AddMapathonAsync(organizer);
        var taskId = await TaskIdAsync(id);
        await CheckAsync(walker, taskId);

        // Act
        var result = await Mapathons.DeleteAsync(organizer.Id, id, (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That(await Reload().Mapathons.AnyAsync(m => m.Id == id), Is.False);
        Assert.That(await Db.StreetTasks.AnyAsync(t => t.MapathonId == id), Is.False);
        Assert.That(await Db.StreetChecks.AnyAsync(c => c.StreetTaskId == taskId), Is.False);
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.Action == "mapathon.delete" && a.Target == $"mapathon:{id}"), Is.True);
    }

    [Test]
    public async Task Changing_or_deleting_one_that_is_gone_says_it_is_missing()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);

        // Act
        var result = await Mapathons.DeleteAsync(organizer.Id, Guid.NewGuid(), [1]);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task The_list_shows_open_ones_to_everyone_and_ended_or_own_ones_on_request()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var other = await AddStaffAsync(StaffRole.Organizer, Malate);
        var openId = await AddMapathonAsync(organizer, name: "Listed open walk");
        var endedId = await AddMapathonAsync(organizer, name: "Listed ended walk");
        var strangersId = await AddMapathonAsync(other, name: "Listed neighbour walk");
        await Mapathons.CloseAsync(organizer.Id, endedId, (await Mapathons.GetAsync(endedId, organizer.Id))!.RowVersion);

        // Act
        var open = await Mapathons.ListAsync(new MapathonFilter("Listed"), null);
        var ended = await Mapathons.ListAsync(new MapathonFilter("Listed", "ended"), null);
        var mine = await Mapathons.ListAsync(new MapathonFilter("Listed", "mine"), organizer.Id);
        var mineSignedOut = await Mapathons.ListAsync(new MapathonFilter("Listed", "mine"), null);

        // Assert
        Assert.That(open.Items.Select(m => m.Id), Is.EquivalentTo(new[] { openId, strangersId }));
        Assert.That(ended.Items.Select(m => m.Id), Is.EqualTo(new[] { endedId }));
        Assert.That(mine.Items.Select(m => m.Id), Is.EquivalentTo(new[] { openId, endedId }));
        Assert.That(mineSignedOut.Items, Is.Empty);
    }

    [Test]
    public async Task The_list_searches_by_name_or_place_and_a_page_past_the_end_shows_the_last_one()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        for (var i = 1; i <= 12; i++)
        {
            await AddMapathonAsync(organizer, name: $"Paged walk {i}");
        }

        // Act
        var byName = await Mapathons.ListAsync(new MapathonFilter("paged walk 12"), null);
        var byPlace = await Mapathons.ListAsync(new MapathonFilter("test malate", Page: 99), null);

        // Assert
        Assert.That(byName.Items.Select(m => m.Name), Is.EqualTo(new[] { "Paged walk 12" }));
        Assert.That(byPlace.Page, Is.EqualTo(byPlace.PageCount));
        Assert.That(byPlace.Items, Is.Not.Empty);
        Assert.That(byPlace.Items, Has.Count.LessThanOrEqualTo(PagedList<MapathonSummary>.PageSize));
    }

    [Test]
    public async Task The_page_of_a_mapathon_shows_progress_and_only_the_owner_may_manage_it()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var walker = await AddUserAsync();
        var second = await AddUserAsync();
        var id = await AddMapathonAsync(organizer, streets: 4);
        await CheckAsync(walker, await TaskIdAsync(id, 0));
        await CheckAsync(second, await TaskIdAsync(id, 0));
        await CheckAsync(walker, await TaskIdAsync(id, 1));

        // Act
        var asOwner = (await Mapathons.GetAsync(id, organizer.Id))!;
        var asWalker = (await Mapathons.GetAsync(id, walker.Id))!;
        var signedOut = (await Mapathons.GetAsync(id, null))!;

        // Assert
        Assert.That(asOwner.Counts, Is.EqualTo(new MapathonCounts(4, 2, 1, 1, 0, 0)));
        Assert.That(asOwner.Counts.Done, Is.EqualTo(1));
        Assert.That(asOwner.CanManage, Is.True);
        Assert.That(asWalker.CanManage, Is.False);
        Assert.That(signedOut.CanManage, Is.False);
        Assert.That(asWalker.Streets.Count(s => s.CheckedByMe), Is.EqualTo(2));
        Assert.That(signedOut.Streets.Any(s => s.CheckedByMe), Is.False);
        Assert.That(await Mapathons.GetAsync(Guid.NewGuid(), null), Is.Null);
    }

    [Test]
    public async Task The_next_street_is_one_waiting_for_a_second_person_that_the_walker_has_not_checked()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var first = await AddUserAsync();
        var second = await AddUserAsync();
        var id = await AddMapathonAsync(organizer, streets: 3);
        var started = await TaskIdAsync(id, 2);
        await CheckAsync(first, started);

        // Act
        var forSecond = (await Mapathons.GetAsync(id, second.Id))!.NextStreetId;
        var forFirst = (await Mapathons.GetAsync(id, first.Id))!.NextStreetId;

        // Assert
        Assert.That(forSecond, Is.EqualTo(started), "pairs finish first");
        Assert.That(forFirst, Is.Not.EqualTo(started), "not the street they already did");
        Assert.That(forFirst, Is.Not.Null);
    }

    [Test]
    public async Task An_ended_mapathon_has_no_next_street()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer);
        await Mapathons.CloseAsync(organizer.Id, id, (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion);

        // Act and assert
        Assert.That((await Mapathons.GetAsync(id, null))!.NextStreetId, Is.Null);
    }

    [Test]
    public async Task The_line_of_each_street_is_kept_and_comes_back_on_the_mapathon_and_the_street_check()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, streets: 4, name: "Lines kept walk");
        var sent = MalateStreets.All.Take(4).ToDictionary(s => s.Key, s => s.Line);

        // Act
        var mapathon = (await Mapathons.GetAsync(id, null))!;
        var street = mapathon.Streets.Single(s => s.Key == MalateStreets.All[3].Key);
        var onCheckPage = (await Checks.GetStreetAsync(street.Id, null))!;

        // Assert
        Assert.That(mapathon.Streets, Has.All.Matches<StreetRow>(s => s?.Line?.SRID == 4326));
        foreach (var row in mapathon.Streets)
        {
            Assert.That(row.Line!.Coordinates.Select(c => new[] { c.X, c.Y }), Is.EqualTo(sent[row.Key]).Within(1e-9), row.Key);
        }

        Assert.That(onCheckPage.Line!.Coordinates, Has.Length.EqualTo(MalateStreets.All[3].Line.Length));
    }

    [Test]
    public async Task A_point_that_repeats_the_one_before_is_left_out_of_the_kept_line()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var first = MalateStreets.All[0];
        var json = System.Text.Json.JsonSerializer.Serialize(new[] { new { key = first.Key, name = first.Name, line = new[] { first.Line[0], first.Line[0], first.Line[1] } } });

        // Act
        var result = await Mapathons.CreateAsync(organizer.Id, new NewMapathon(
            "Repeated point walk", null, PhilippineTime.Today(App.Clock).AddDays(5), MalatePlace(), json));

        // Assert
        var street = (await Mapathons.GetAsync(result.Value, null))!.Streets.Single();
        Assert.That(street.Line!.NumPoints, Is.EqualTo(2));
    }

    [Test]
    public async Task An_ended_mapathon_cannot_be_edited()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Too late to edit");
        await Mapathons.CloseAsync(organizer.Id, id, (await Mapathons.GetAsync(id, organizer.Id))!.RowVersion);
        var ended = (await Mapathons.GetAsync(id, organizer.Id))!;

        // Act
        var result = await Mapathons.UpdateAsync(organizer.Id, id, new MapathonChanges("New name", null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), ended.RowVersion));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(result.MessageKey, Is.EqualTo("mapathon_error_ended"));
        Assert.That((await Mapathons.GetAsync(id, null))!.Name, Is.EqualTo("Too late to edit"));
    }

    [Test]
    public async Task An_organizer_is_offered_only_the_places_of_their_role_and_places_inside_them()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var cityOrganizer = await AddStaffAsync(StaffRole.Organizer, Manila);
        var walker = await AddUserAsync();

        // Act
        var own = await Mapathons.AreaChoicesAsync(organizer.Id);
        var city = await Mapathons.AreaChoicesAsync(cityOrganizer.Id);
        var none = await Mapathons.AreaChoicesAsync(walker.Id);

        // Assert
        Assert.That(own.Select(a => a.Code), Is.EqualTo(new[] { Malate }));
        Assert.That(city.Select(a => a.Code), Is.EquivalentTo(new[] { Manila, Malate }));
        Assert.That(none, Is.Empty);
    }
}
