using Landas.Web.Services.Geo;

namespace Landas.Tests.Services;

public class MapCellTests
{
    [TestCase(14.5995, 120.9842, "145_1209")]
    [TestCase(14.5, 121.0, "145_1210")]
    [TestCase(10.3157, 123.8854, "103_1238")]
    public void At_finds_the_cell_of_a_position(double latitude, double longitude, string expected)
    {
        // Act and assert
        Assert.That(MapCell.At(latitude, longitude)?.Id, Is.EqualTo(expected));
    }

    [Test]
    public void Parse_gives_the_middle_and_edges_of_the_cell()
    {
        // Act
        var cell = MapCell.Parse("145_1209")!;

        // Assert
        Assert.That((cell.Latitude, cell.Longitude), Is.EqualTo((14.55, 120.95)));
        Assert.That((cell.West, cell.South, cell.East, cell.North), Is.EqualTo((120.9, 14.5, 121.0, 14.6)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("14.5,120.9")]
    [TestCase("145_1209\n")]
    [TestCase("999_9999")]
    [TestCase("10_1209")]
    public void Parse_refuses_anything_that_is_not_a_cell_in_the_philippines(string? id)
    {
        // Act and assert
        Assert.That(MapCell.Parse(id), Is.Null);
    }

    [TestCase(35.6, 139.7)]
    [TestCase(double.NaN, 121.0)]
    public void At_refuses_positions_outside_the_philippines(double latitude, double longitude)
    {
        // Act and assert
        Assert.That(MapCell.At(latitude, longitude), Is.Null);
    }
}
