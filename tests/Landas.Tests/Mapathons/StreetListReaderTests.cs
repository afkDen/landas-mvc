using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class StreetListReaderTests
{
    private static readonly NetTopologySuite.Geometries.MultiPolygon Area = MalateStreets.Area();

    [Test]
    public void Real_streets_inside_the_area_are_accepted_with_clean_names()
    {
        // Act
        var result = StreetListReader.Read(MalateStreets.Json(8), Area);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        Assert.That(result.Value.Select(s => s.Key), Is.EqualTo(MalateStreets.All.Select(s => s.Key)));
        Assert.That(result.Value[0].Name, Is.EqualTo("A. Mabini Street"));
    }

    [Test]
    public void A_street_with_no_name_is_kept_without_one()
    {
        // Arrange
        var json = JsonSerializer.Serialize(new[] { new { key = "w914968159:5-6", name = "  \u200b ", line = MalateStreets.All[0].Line } });

        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.Value.Single().Name, Is.Null);
    }

    [Test]
    public void Names_lose_hidden_characters_and_extra_spaces()
    {
        // Arrange
        var json = JsonSerializer.Serialize(new[] { new { key = "w914968159:5-6", name = "A.\u202e  Mabini\n Street", line = MalateStreets.All[0].Line } });

        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.Value.Single().Name, Is.EqualTo("A. Mabini Street"));
    }

    [TestCase(null, "console_mapathon_new_none")]
    [TestCase("", "console_mapathon_new_none")]
    [TestCase("[]", "console_mapathon_new_none")]
    [TestCase("null", "console_mapathon_new_none")]
    [TestCase("{", "mapathon_error_streets_read")]
    [TestCase("[null]", "mapathon_error_streets_bad")]
    [TestCase("""[{"key":"w1:5-6","line":[[120.984,14.571],[120.985,14.571]],"extra":1}]""", "mapathon_error_streets_read")]
    public void A_list_that_is_empty_or_not_in_the_expected_shape_is_refused(string? json, string key)
    {
        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo(key));
    }

    [TestCase("w1:6-5")]
    [TestCase("w1:5-5")]
    [TestCase("x1:5-6")]
    [TestCase("w1:5-6;drop")]
    [TestCase("w12345678901234:5-6")]
    [TestCase("")]
    public void A_key_the_map_could_not_have_made_is_refused(string key)
    {
        // Arrange
        var json = JsonSerializer.Serialize(new[] { new { key, name = "x", line = MalateStreets.All[0].Line } });

        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo("mapathon_error_streets_bad"));
    }

    [Test]
    public void A_line_with_one_point_a_point_abroad_or_too_short_or_too_long_is_refused()
    {
        // Act and assert
        double[][][] lines =
        [
            [[120.984, 14.571]],
            [[120.984, 14.571], [0, 0]],
            [[120.984, 14.571], [120.98401, 14.57101]],
            [[120.984, 14.571], [121.1, 14.7]]
        ];
        foreach (var line in lines)
        {
            var json = JsonSerializer.Serialize(new[] { new { key = "w1:5-6", name = "x", line } });

            Assert.That(StreetListReader.Read(json, Area).FieldErrors["StreetsJson"], Is.EqualTo("mapathon_error_streets_bad"));
        }
    }

    [Test]
    public void A_street_outside_the_area_is_refused()
    {
        // Arrange
        var json = JsonSerializer.Serialize(new[] { new { key = "w1:5-6", name = "Far away", line = new[] { new[] { 121.05, 14.6 }, new[] { 121.051, 14.6 } } } });

        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo("mapathon_error_streets_outside"));
    }

    [Test]
    public void The_same_street_twice_is_refused()
    {
        // Arrange
        var one = MalateStreets.All[0];

        // Act
        var result = StreetListReader.Read(MalateStreets.Json([one, one]), Area);

        // Assert
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo("mapathon_error_streets_twice"));
    }

    [Test]
    public void More_than_120_streets_are_refused()
    {
        // Arrange
        var many = Enumerable.Range(1, StreetListReader.MaxStreets + 1)
            .Select(i => new { key = $"w{i}:0-1", name = "x", line = MalateStreets.All[0].Line });

        // Act
        var result = StreetListReader.Read(JsonSerializer.Serialize(many), Area);

        // Assert
        Assert.That(result.FieldErrors["StreetsJson"], Is.EqualTo("console_mapathon_new_too_big"));
    }

    [Test]
    public void A_very_long_name_is_cut_to_the_size_the_table_holds()
    {
        // Arrange
        var json = JsonSerializer.Serialize(new[] { new { key = "w914968159:5-6", name = new string('a', 500), line = MalateStreets.All[0].Line } });

        // Act
        var result = StreetListReader.Read(json, Area);

        // Assert
        Assert.That(result.Value.Single().Name, Has.Length.EqualTo(StreetListReader.MaxNameLength));
    }
}
