using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Geo;

/// <summary>Makes shapes that SQL Server's <c>geography</c> type accepts. X is longitude and Y is latitude.</summary>
public static class GeoShapes
{
    private static readonly GeometryFactory Factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    public static Point Point(double longitude, double latitude) => Factory.CreatePoint(new Coordinate(longitude, latitude));

    /// <summary>A line through points of [longitude, latitude]. Points that repeat the one before are left out.</summary>
    public static LineString Line(IEnumerable<double[]> points)
    {
        var path = new List<Coordinate>();
        foreach (var point in points)
        {
            var next = new Coordinate(point[0], point[1]);
            if (path.Count == 0 || !path[^1].Equals2D(next))
            {
                path.Add(next);
            }
        }

        return Factory.CreateLineString([.. path]);
    }

    /// <summary>A rectangle, for "inside this cell" queries.</summary>
    public static Polygon Box(double west, double south, double east, double north) => Factory.CreatePolygon(
    [
        new Coordinate(west, south), new Coordinate(east, south), new Coordinate(east, north),
        new Coordinate(west, north), new Coordinate(west, south)
    ]);

    /// <summary>
    /// Builds an area from polygons, each a list of rings (outer ring first, then holes) of [longitude, latitude].
    /// SQL Server takes the land on the left of the line, so outer rings must run counterclockwise and holes
    /// clockwise. The other way round would mean the whole earth except the city.
    /// </summary>
    public static MultiPolygon MultiPolygon(IEnumerable<IReadOnlyList<double[][]>> polygons) =>
        Factory.CreateMultiPolygon([.. polygons.Select(ToPolygon)]);

    private static Polygon ToPolygon(IReadOnlyList<double[][]> rings) => Factory.CreatePolygon(
        ToRing(rings[0], counterClockwise: true),
        [.. rings.Skip(1).Select(ring => ToRing(ring, counterClockwise: false))]);

    private static LinearRing ToRing(double[][] points, bool counterClockwise)
    {
        var ring = Factory.CreateLinearRing([.. points.Select(p => new Coordinate(p[0], p[1]))]);
        return ring.IsCCW == counterClockwise ? ring : (LinearRing)ring.Reverse();
    }
}
