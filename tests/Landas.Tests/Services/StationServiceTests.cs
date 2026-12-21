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
    public async Task Say_ByAWalker_ShowsForOneDayAndKeepsNoName()
    {
        // Arrange
        var elevator = await ElevatorInAsync(Manila);
        var (slug, id) = Split(elevator.Key);

        // Act
        await Stations.SayAsync(slug, id, working: false);

        // Assert
        var row = await Reload().Facilities.AsNoTracking().SingleAsync(f => f.Id == elevator.Id);
        Assert.That((row.Status, row.Source, row.UpdatedById), Is.EqualTo((FacilityStatus.OutOfOrder, FacilitySource.Walker, (Guid?)null)));
        Assert.That(Read(row, 23), Is.EqualTo(FacilityState.NotWorking));
        Assert.That(Read(row, 25), Is.EqualTo(FacilityState.NotCheckedToday));
    }

    [Test]
    public async Task Say_AboutSomethingThatIsNotThere_IsNotFound()
    {
        var result = await Stations.SayAsync("lrt1-monumento", "elevator-99", working: true);

        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task UpdateStatus_InTheirOwnCity_IsSavedAndRecorded()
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
    public async Task UpdateStatus_InAnotherCityOrWithoutTheRole_IsRefused()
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
        Assert.That((await Stations.ListAsync(manager.Id, null, 1)).Rows, Has.None.Matches<StationRow>(s => s.Slug == Split(elevator.Key).Slug));
    }

    [Test]
    public async Task UpdateStatus_WithRepairDays_ClosesFromTheFirstMorningToTheLastNight()
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        var today = DateOnly.FromDateTime(App.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(8)).DateTime);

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
    public async Task UpdateStatus_WithDaysThatMakeNoSense_IsRefused(int from, int? until)
    {
        // Arrange
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var elevator = await ElevatorInAsync(Manila);
        var today = DateOnly.FromDateTime(App.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(8)).DateTime);
        var news = new FacilityNews(null, today.AddDays(from), until is { } days ? today.AddDays(days) : null);

        // Act
        var result = await Stations.UpdateStatusAsync(manager.Id, elevator.Id, news, elevator.RowVersion);

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("RepairsUntil"));
    }

    [Test]
    public async Task UpdateStatus_AfterSomeoneElseChangedIt_SaysSo()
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
    public async Task AddEditAndDelete_AreForAdminsOnly()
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

    private async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        return user;
    }
}
