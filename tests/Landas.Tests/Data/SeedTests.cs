using Landas.Tests.Support;
using Landas.Web.Data.Seed;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Data;

public class SeedTests : DatabaseTest
{
    [Test]
    public async Task Seeding_twice_adds_nothing_the_second_time()
    {
        // Arrange
        await Get<DemoSeeder>().SeedAsync();
        var before = await CountRowsAsync();

        // Act
        await Get<DatabaseSeeder>().SeedAsync();
        await Get<DemoSeeder>().SeedAsync();

        // Assert
        Assert.That(await CountRowsAsync(), Is.EqualTo(before));
        Assert.That(before, Has.All.GreaterThan(0));
    }

    [TestCase(120.9822, 14.5832, "Manila")]
    [TestCase(121.0244, 14.5547, "Makati")]
    [TestCase(123.8907, 10.3157, "Cebu City")]
    public async Task A_point_is_inside_the_right_city_and_no_other(double longitude, double latitude, string city)
    {
        // Arrange
        var point = GeoShapes.Point(longitude, latitude);

        // Act
        var found = await Db.Areas.Where(a => !a.IsDemo && a.Boundary!.Intersects(point)).Select(a => a.Name).ToListAsync();

        // Assert
        Assert.That(found, Is.EqualTo(new[] { city }));
    }

    [Test]
    public async Task Every_station_lies_near_the_city_it_is_listed_in()
    {
        // Act: outlines are simplified, so a station on the border may fall a little outside.
        var far = await Db.Stations.Where(s => s.Area!.Boundary!.Distance(s.Location) > 300).Select(s => s.Slug).ToListAsync();

        // Assert
        Assert.That(far, Is.Empty);
    }

    [Test]
    public async Task Demo_rows_say_they_are_a_demo()
    {
        // Act
        await Get<DemoSeeder>().SeedAsync();

        // Assert
        var notes = await Db.Reports.Where(r => r.IsDemo).Select(r => r.Note!).ToListAsync();
        Assert.That(notes, Has.All.StartsWith("Demo"));
        Assert.That(await Db.Users.AnyAsync(u => u.IsDemo), Is.False, "no password is set, so no accounts");
    }

    private async Task<int[]> CountRowsAsync() =>
    [
        await Db.Roles.CountAsync(), await Db.ProblemKinds.CountAsync(), await Db.Areas.CountAsync(),
        await Db.Stations.CountAsync(), await Db.Facilities.CountAsync(), await Db.Reports.CountAsync(),
        await Db.Repairs.CountAsync(), await Db.StreetTasks.CountAsync()
    ];
}
