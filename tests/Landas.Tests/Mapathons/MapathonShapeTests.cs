using Landas.Tests.Support;
using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class MapathonShapeTests
{
    [Test]
    public void A_box_in_the_philippines_becomes_an_area()
    {
        // Act
        var result = MapathonShape.FromBox(MalateStreets.West, MalateStreets.South, MalateStreets.East, MalateStreets.North);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That(result.Value.EnvelopeInternal.Width, Is.EqualTo(0.004).Within(1e-9));
    }

    [TestCase(120.99, 14.57, 121.01, 14.58)]
    [TestCase(120.98, 14.57, 120.9804, 14.5705)]
    public void A_box_exactly_at_either_size_limit_is_allowed(double west, double south, double east, double north)
    {
        // Act
        var result = MapathonShape.FromBox(west, south, east, north);

        // Assert
        Assert.That(result.Succeeded, Is.True);
    }

    [TestCase(120.0, 14.0, 120.05, 14.05, "mapathon_error_shape_wide")]
    [TestCase(120.99, 14.57, 121.010001, 14.58, "mapathon_error_shape_wide")]
    [TestCase(120.98, 14.57, 120.9804, 14.570499, "mapathon_error_shape_small")]
    [TestCase(120.98, 14.57, 120.9802, 14.5702, "mapathon_error_shape_small")]
    [TestCase(0.0, 0.0, 0.01, 0.01, "mapathon_error_shape_place")]
    [TestCase(120.98, 14.57, 120.98, 14.58, "mapathon_error_shape_crossed")]
    public void A_box_that_is_too_big_too_small_abroad_or_inside_out_is_refused(double west, double south, double east, double north, string key)
    {
        // Act
        var result = MapathonShape.FromBox(west, south, east, north);

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.FieldErrors["Shape"], Is.EqualTo(key));
    }

    [Test]
    public void A_drawn_polygon_is_read_from_geojson_and_closed_when_needed()
    {
        // Arrange
        var json = """{"type":"Polygon","coordinates":[[[120.983,14.5695],[120.987,14.5695],[120.987,14.573],[120.983,14.573]]]}""";

        // Act
        var result = MapathonShape.FromGeoJson(json);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That(result.Value.NumPoints, Is.EqualTo(5));
    }

    [Test]
    public void A_bow_tie_is_refused_because_it_crosses_itself()
    {
        // Arrange
        var json = """{"type":"Polygon","coordinates":[[[120.983,14.5695],[120.987,14.573],[120.987,14.5695],[120.983,14.573],[120.983,14.5695]]]}""";

        // Act
        var result = MapathonShape.FromGeoJson(json);

        // Assert
        Assert.That(result.FieldErrors["Shape"], Is.EqualTo("mapathon_error_shape_crossed"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not json")]
    [TestCase("""{"type":"Point","coordinates":[120.98,14.57]}""")]
    [TestCase("""{"type":"Polygon","coordinates":[]}""")]
    [TestCase("""{"type":"Polygon","coordinates":[[[120.98,14.57],[120.99,14.57]]]}""")]
    [TestCase("""{"type":"Polygon","coordinates":[[["a","b"],[1,2],[3,4]]]}""")]
    [TestCase("""{"type":"Polygon","coordinates":[[[120.98,14.57],[120.99,14.57],[120.99,14.58]],[[120.981,14.571],[120.982,14.571],[120.982,14.572]]]}""")]
    public void Anything_that_is_not_a_simple_polygon_is_refused_with_a_plain_message(string? json)
    {
        // Act
        var result = MapathonShape.FromGeoJson(json);

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.FieldErrors["Shape"], Does.StartWith("mapathon_error_shape_"));
    }

    [Test]
    public void The_area_can_be_given_back_to_the_map_as_geojson()
    {
        // Arrange
        var area = MalateStreets.Area();

        // Act
        var json = System.Text.Json.JsonSerializer.Serialize(MapathonShape.ToGeoJson(area));

        // Assert
        Assert.That(json, Does.StartWith("{\"type\":\"MultiPolygon\",\"coordinates\":[[[[120.983,14.5695]"));
    }
}
