using Landas.Web.Services.Geo;
using NetTopologySuite.Geometries;
using System.Text.Json;

namespace Landas.Web.Services.Mapathons;

/// <summary>
/// Reads and checks the area of a mapathon: a box or a drawn polygon, small enough to walk in an afternoon.
/// A problem is reported on the form field <c>Shape</c>.
/// </summary>
public static class MapathonShape
{
    /// <summary>About 2.2 km. A bigger area has more streets than a group can check.</summary>
    public const double MaxSpanDegrees = 0.02;

    /// <summary>About 55 m. A smaller area has no street worth checking.</summary>
    public const double MinSpanDegrees = 0.0005;

    private const int MaxCorners = 50;

    public static ServiceResult<MultiPolygon> FromBox(double west, double south, double east, double north) =>
        Build([[west, south], [east, south], [east, north], [west, north]]);

    /// <summary>Reads a GeoJSON Polygon without holes, as the map's area part writes it.</summary>
    public static ServiceResult<MultiPolygon> FromGeoJson(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? "");
            var root = document.RootElement;
            if (root.GetProperty("type").GetString() != "Polygon" || root.GetProperty("coordinates").GetArrayLength() != 1)
            {
                return Unreadable();
            }

            var ring = root.GetProperty("coordinates")[0].EnumerateArray()
                .Select(point => point.EnumerateArray().Select(number => number.GetDouble()).ToArray())
                .ToList();
            return Build(ring);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Unreadable();
        }
    }

    /// <summary>The area as a GeoJSON MultiPolygon, for the map screens.</summary>
    public static object ToGeoJson(MultiPolygon shape) => new
    {
        type = "MultiPolygon",
        coordinates = shape.Geometries.Cast<Polygon>().Select(polygon => new[]
        {
            polygon.ExteriorRing.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray()
        }).ToArray()
    };

    internal static double SpanDegrees(MultiPolygon shape)
    {
        var box = shape.EnvelopeInternal;
        // Subtracting longitudes can turn a span of 0.02 into 0.02000000000001.
        return Math.Round(Math.Max(box.Width, box.Height), 12);
    }

    private static ServiceResult<MultiPolygon> Build(List<double[]> points)
    {
        if (points.Any(p => p.Length < 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]) || !MapCell.IsInPhilippines(p[1], p[0])))
        {
            return ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_place");
        }

        if (points.Count > 1 && points[0][0] == points[^1][0] && points[0][1] == points[^1][1])
        {
            points.RemoveAt(points.Count - 1);
        }

        if (points.Count < 3 || points.Count > MaxCorners)
        {
            return Unreadable();
        }

        double[][] ring = [.. points.Select(p => new[] { p[0], p[1] }), [points[0][0], points[0][1]]];
        var shape = GeoShapes.MultiPolygon([new[] { ring }]);
        if (!shape.IsValid || shape.Area <= 0)
        {
            return ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_crossed");
        }

        var span = SpanDegrees(shape);
        if (span > MaxSpanDegrees)
        {
            return ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_wide");
        }

        return span < MinSpanDegrees
            ? ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_small")
            : ServiceResult<MultiPolygon>.Ok(shape);
    }

    private static ServiceResult<MultiPolygon> Unreadable() =>
        ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_read");
}
