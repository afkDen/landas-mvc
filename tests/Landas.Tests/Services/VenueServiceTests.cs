using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Stations;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class VenueServiceTests : DatabaseTest
{
    private const string Manila = "1380600000";
    private const string Makati = "1380300000";
    private static int _nextRef = 100;

    private IVenueService Venues => Get<IVenueService>();

    /// <summary>A building in Manila.</summary>
    private static VenueInput Mall() => new($"w{_nextRef++}", "Test mall", "10 AM to 9 PM", 14.5832, 120.9822);

    [Test]
    public async Task Create_ByAnAdmin_FindsTheCityFromTheEntrance()
    {
        // Arrange
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        // Act
        var result = await Venues.CreateAsync(admin.Id, Mall());

        // Assert
        var row = await Reload().Venues.SingleAsync(v => v.Id == result.Value);
        Assert.That(row.AreaCode, Is.EqualTo(Manila));
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.Action == "venue.add" && a.Target == $"venue:{row.OsmRef}"), Is.True);
    }

    [Test]
    public async Task Create_ByAVenueManager_IsRefused()
    {
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);

        var result = await Venues.CreateAsync(manager.Id, Mall());

        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
    }

    [Test]
    public async Task Create_TwiceForOneBuilding_IsRefused()
    {
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var mall = Mall();
        await Venues.CreateAsync(admin.Id, mall);

        var result = await Venues.CreateAsync(admin.Id, mall);

        Assert.That(result.FieldErrors, Contains.Key("OsmRef"));
    }

    [TestCase(35.68, 139.69, Description = "Tokyo")]
    [TestCase(14.0, 119.0, Description = "the sea")]
    public async Task Create_OutsideEveryKnownArea_IsRefused(double latitude, double longitude)
    {
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        var result = await Venues.CreateAsync(admin.Id, Mall() with { Latitude = latitude, Longitude = longitude });

        Assert.That(result.FieldErrors, Contains.Key("Latitude"));
    }

    [Test]
    public async Task Update_ByTheManagerOfThatCity_ChangesHoursButNotWhichBuildingItIs()
    {
        // Arrange
        var venue = await AddVenueAsync();
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);

        // Act
        var result = await Venues.UpdateAsync(manager.Id, venue.Id, Mall() with { Hours = "24 hours" }, venue.RowVersion);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        var row = await Reload().Venues.SingleAsync(v => v.Id == venue.Id);
        Assert.That((row.HoursOverride, row.OsmRef), Is.EqualTo(("24 hours", venue.OsmRef)));
    }

    [Test]
    public async Task Update_FromAnotherCityOrMovingItOutOfTheirCity_IsRefused()
    {
        // Arrange
        var venue = await AddVenueAsync();
        var outsider = await AddStaffAsync(StaffRole.VenueManager, Makati);
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);

        // Act
        var other = await Venues.UpdateAsync(outsider.Id, venue.Id, Mall(), venue.RowVersion);
        var moved = await Venues.UpdateAsync(manager.Id, venue.Id, Mall() with { Latitude = 14.5547, Longitude = 121.0244 }, venue.RowVersion);

        // Assert
        Assert.That(other.Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That(moved.FieldErrors, Contains.Key("Latitude"));
        Assert.That((await Reload().Venues.SingleAsync(v => v.Id == venue.Id)).AreaCode, Is.EqualTo(Manila));
    }

    [Test]
    public async Task Update_WithAnOldPage_SaysSomeoneElseChangedItFirst()
    {
        // Arrange
        var venue = await AddVenueAsync();
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        await Venues.UpdateAsync(manager.Id, venue.Id, Mall() with { Hours = "First" }, venue.RowVersion);
        Reload();

        // Act
        var result = await Venues.UpdateAsync(manager.Id, venue.Id, Mall() with { Hours = "Second" }, venue.RowVersion);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That((await Reload().Venues.SingleAsync(v => v.Id == venue.Id)).HoursOverride, Is.EqualTo("First"));
    }

    [Test]
    public async Task Delete_IsForAdminsOnly()
    {
        // Arrange
        var venue = await AddVenueAsync();
        var manager = await AddStaffAsync(StaffRole.VenueManager, Manila);
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        // Act
        var refused = await Venues.DeleteAsync(manager.Id, venue.Id, venue.RowVersion);
        var deleted = await Venues.DeleteAsync(admin.Id, venue.Id, venue.RowVersion);

        // Assert
        Assert.That(refused.Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That(deleted.Succeeded, Is.True);
        Assert.That(await Reload().Venues.AnyAsync(v => v.Id == venue.Id), Is.False);
    }

    private async Task<Venue> AddVenueAsync()
    {
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var created = await Venues.CreateAsync(admin.Id, Mall());
        return await Reload().Venues.AsNoTracking().SingleAsync(v => v.Id == created.Value);
    }

    private async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        return user;
    }
}
