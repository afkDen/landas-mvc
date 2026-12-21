using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Stations;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class StationServiceTests : DatabaseTest
{
    private const string Manila = "1380600000";
    private const string Makati = "1380300000";

    private IStationService Stations => Get<IStationService>();

    [Test]
    public async Task Say_by_a_walker_shows_for_one_day()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var elevator = await ElevatorInAsync(Manila);
        var (slug, id) = Split(elevator.Key);

        // Act
        await Stations.SayAsync(walker.Id, slug, id, working: false);

        // Assert
        var row = await Reload().Facilities.AsNoTracking().SingleAsync(f => f.Id == elevator.Id);
        Assert.That((row.Status, row.Source, row.UpdatedById), Is.EqualTo((FacilityStatus.OutOfOrder, FacilitySource.Walker, walker.Id)));
        Assert.That(Read(row, 23), Is.EqualTo(FacilityState.NotWorking));
        Assert.That(Read(row, 25), Is.EqualTo(FacilityState.NotCheckedToday));
    }

    [Test]
    public async Task Say_about_something_that_is_not_there_is_not_found()
    {
        // Act
        var result = await Stations.SayAsync((await AddWalkerAsync()).Id, "lrt1-monumento", "elevator-99", working: true);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task Say_after_the_staff_is_refused_for_as_long_as_their_news_lasts()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var walker = await AddWalkerAsync();
        var elevator = await ElevatorInAsync(Manila);
        var (slug, id) = Split(elevator.Key);
        await Stations.UpdateStatusAsync(manager.Id, elevator.Id, new FacilityNews(true, null, null), elevator.RowVersion);

        // Act
        var sameDay = await Stations.SayAsync(walker.Id, slug, id, working: false);
        var kept = await Reload().Facilities.AsNoTracking().SingleAsync(f => f.Id == elevator.Id);
        App.Clock.Advance(FacilityReading.NewsLasts + TimeSpan.FromMinutes(1));
        var nextDay = await Stations.SayAsync(walker.Id, slug, id, working: false);
        var changed = await Reload().Facilities.AsNoTracking().SingleAsync(f => f.Id == elevator.Id);

        // Assert
        Assert.That((sameDay.Error, sameDay.MessageKey), Is.EqualTo((ServiceError.Conflict, "station_report_staff")));
        Assert.That((kept.Status, kept.Source), Is.EqualTo((FacilityStatus.Working, FacilitySource.VenueManager)));
        Assert.That(nextDay.Succeeded, Is.True);
        Assert.That((changed.Status, changed.Source), Is.EqualTo((FacilityStatus.OutOfOrder, FacilitySource.Walker)));
    }

    [Test]
    public async Task Say_by_an_account_made_today_is_thanked_but_not_saved()
    {
        // Arrange
        var elevator = await ElevatorInAsync(Manila);
        var (slug, id) = Split(elevator.Key);

        // Act
        var result = await Stations.SayAsync((await AddUserAsync()).Id, slug, id, working: false);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That((await Reload().Facilities.SingleAsync(f => f.Id == elevator.Id)).UpdatedAt, Is.Null);
    }

    [Test]
    public async Task UpdateStatus_in_their_own_city_is_saved_and_recorded()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);

        // Act
        var result = await Stations.UpdateStatusAsync(manager.Id, elevator.Id, new FacilityNews(true, null, null), elevator.RowVersion);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        var row = await Reload().Facilities.SingleAsync(f => f.Id == elevator.Id);
        Assert.That((row.Status, row.Source, row.UpdatedById), Is.EqualTo((FacilityStatus.Working, FacilitySource.VenueManager, manager.Id)));
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.ActorId == manager.Id && a.Action == "facility.update"), Is.True);
    }

    [Test]
    public async Task UpdateStatus_in_another_city_or_without_the_role_is_refused()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Makati);
        var walker = await AddUserAsync();
        var elevator = await ElevatorInAsync(Manila);
        var news = new FacilityNews(true, null, null);

        // Act
        var otherCity = await Stations.UpdateStatusAsync(manager.Id, elevator.Id, news, elevator.RowVersion);
        var noRole = await Stations.UpdateStatusAsync(walker.Id, elevator.Id, news, elevator.RowVersion);

        // Assert
        Assert.That(new[] { otherCity.Error, noRole.Error }, Is.All.EqualTo(ServiceError.Forbidden));
        Assert.That((await Stations.ListAsync(manager.Id, null, 1)).Rows, Has.None.Matches<StationRow>(s => s?.Slug == Split(elevator.Key).Slug));
    }

    [Test]
    public async Task UpdateStatus_with_repair_days_closes_from_the_first_morning_to_the_last_night()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        var today = PhilippineTime.Today(App.Clock);

        // Act
        await Stations.UpdateStatusAsync(manager.Id, elevator.Id, new FacilityNews(null, today, today), elevator.RowVersion);

        // Assert
        var row = await Reload().Facilities.AsNoTracking().SingleAsync(f => f.Id == elevator.Id);
        Assert.That(Read(row, 0), Is.EqualTo(FacilityState.ClosedForRepairs));
        Assert.That(Read(row, 24), Is.Not.EqualTo(FacilityState.ClosedForRepairs));
        Assert.That(row.PlannedUntil!.Value.ToOffset(TimeSpan.FromHours(8)).Day, Is.EqualTo(today.Day));
    }

    [TestCase(3, 1, Description = "ends before it starts")]
    [TestCase(-5, -1, Description = "already over")]
    [TestCase(0, 400, Description = "longer than a year")]
    [TestCase(1, null, Description = "no last day")]
    [TestCase(-400, 1, Description = "started more than a year ago")]
    public async Task UpdateStatus_with_days_that_make_no_sense_is_refused(int from, int? until)
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        var today = PhilippineTime.Today(App.Clock);
        var news = new FacilityNews(null, today.AddDays(from), until is { } days ? today.AddDays(days) : null);

        // Act
        var result = await Stations.UpdateStatusAsync(manager.Id, elevator.Id, news, elevator.RowVersion);

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("RepairsUntil"));
    }

    [Test]
    public async Task UpdateStatus_after_someone_else_changed_it_says_so()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        await Stations.UpdateStatusAsync(manager.Id, elevator.Id, new FacilityNews(true, null, null), elevator.RowVersion);
        Reload();

        // Act
        var result = await Stations.UpdateStatusAsync(manager.Id, elevator.Id, new FacilityNews(false, null, null), elevator.RowVersion);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
    }

    [Test]
    public async Task AddEditAndDelete_are_for_admins_only()
    {
        // Arrange
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        var slug = Split(elevator.Key).Slug;

        // Act and assert: the manager may not touch the list.
        Assert.That((await Stations.AddFacilityAsync(manager.Id, slug, FacilityKind.Ramp, null)).Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That((await Stations.DeleteFacilityAsync(manager.Id, elevator.Id, elevator.RowVersion)).Error, Is.EqualTo(ServiceError.Forbidden));

        // The admin may, and each new one gets the next number.
        await Stations.AddFacilityAsync(admin.Id, slug, FacilityKind.Ramp, "North side");
        await Stations.AddFacilityAsync(admin.Id, slug, FacilityKind.Ramp, null);
        var ramps = await Reload().Facilities.AsNoTracking().Where(f => f.Kind == FacilityKind.Ramp && f.Station!.Slug == slug).OrderBy(f => f.Key).ToListAsync();
        Assert.That(ramps.Select(f => f.Key), Is.EqualTo(new[] { $"{slug}/ramp-1", $"{slug}/ramp-2" }));

        await Stations.EditFacilityAsync(admin.Id, ramps[1].Id, FacilityKind.Ramp, " South side ", ramps[1].RowVersion);
        await Stations.DeleteFacilityAsync(admin.Id, ramps[0].Id, ramps[0].RowVersion);
        var left = await Reload().Facilities.SingleAsync(f => f.Kind == FacilityKind.Ramp && f.Station!.Slug == slug);
        Assert.That(left.Label, Is.EqualTo("South side"));
    }

    private FacilityState Read(Facility f, int hoursFromNow) => FacilityReading.Read(
        f.Status, f.UpdatedAt, f.PlannedFrom, f.PlannedUntil, App.Clock.GetUtcNow().AddHours(hoursFromNow));

    /// <summary>An elevator no other test here has used.</summary>
    private async Task<Facility> ElevatorInAsync(string areaCode) => await Reload().Facilities.AsNoTracking()
        .Where(f => f.Kind == FacilityKind.Elevator && f.Station!.AreaCode == areaCode && f.UpdatedAt == null && f.PlannedFrom == null)
        .OrderBy(f => f.Key)
        .FirstAsync();

    private static (string Slug, string Id) Split(string key) => (key[..key.IndexOf('/')], key[(key.IndexOf('/') + 1)..]);

    /// <summary>A person whose account is old enough to have a say.</summary>
    private async Task<ApplicationUser> AddWalkerAsync()
    {
        var user = await AddUserAsync();
        user.CreatedAt = App.Clock.GetUtcNow().AddDays(-2);
        await Db.SaveChangesAsync();
        return user;
    }

    private async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        return user;
    }
}
