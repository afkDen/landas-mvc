using System.Text.Json;
using System.Text.Json.Serialization;
using Landas.Web.Services.Geo;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Mapathons;

/// <summary>One street to check, as the organizer's phone found it on the map.</summary>
public sealed record PlannedStreet(string Key, string? Name, LineString Line);

/// <summary>
/// Reads the street list a phone sends when a mapathon is made: a JSON list of
/// <c>{ "key": "w914968159:5-6", "name": "A. Mabini Street", "line": [[120.98, 14.57], [120.99, 14.58]] }</c>.
/// Nothing in it is trusted: keys, names and shapes are checked, and every street must lie inside the area.
/// The line of each street is checked, kept, and drawn on the map for volunteers.
/// </summary>
public static class StreetListReader
{
    public const int MaxStreets = 120;
    public const int MaxNameLength = 200;
    private const int MaxJsonLength = 600_000;
    private const int MaxPoints = 200;
    private const double MinMetres = 10, MaxMetres = 1500;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ServiceResult<IReadOnlyList<PlannedStreet>> Read(string? json, Geometry area)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail("console_mapathon_new_none");
        }

        if (json.Length > MaxJsonLength)
        {
            return Fail("mapathon_error_streets_read");
        }

        List<StreetInput>? streets;
        try
        {
            streets = JsonSerializer.Deserialize<List<StreetInput>>(json, Options);
        }
        catch (JsonException)
        {
            return Fail("mapathon_error_streets_read");
        }

        if (streets is null || streets.Count == 0)
        {
            return Fail("console_mapathon_new_none");
        }

        if (streets.Count > MaxStreets)
        {
            return Fail("console_mapathon_new_too_big");
        }

        var planned = new List<PlannedStreet>();
        foreach (var street in streets)
        {
            if (street is null || !StreetKey.IsValid(street.Key) || !IsWalkableLine(street.Line, out var middle))
            {
                return Fail("mapathon_error_streets_bad");
            }

            if (!area.Contains(area.Factory.CreatePoint(middle)))
            {
                return Fail("mapathon_error_streets_outside");
            }

            var name = PlainText.Clean(street.Name);
            planned.Add(new PlannedStreet(street.Key!, name is { Length: > MaxNameLength } ? name[..MaxNameLength] : name, GeoShapes.Line(street.Line!)));
        }

        return planned.Select(p => p.Key).Distinct().Count() != planned.Count
            ? Fail("mapathon_error_streets_twice")
            : ServiceResult<IReadOnlyList<PlannedStreet>>.Ok(planned);
    }

    private static ServiceResult<IReadOnlyList<PlannedStreet>> Fail(string key) =>
        ServiceResult<IReadOnlyList<PlannedStreet>>.Invalid("StreetsJson", key);

    /// <summary>A line of 2 to 200 points in the Philippines, 10 m to 1.5 km long. Also finds its halfway point.</summary>
    private static bool IsWalkableLine(List<double[]>? line, out Coordinate middle)
    {
        middle = new Coordinate();
        if (line is null || line.Count < 2 || line.Count > MaxPoints
            || line.Any(p => p is null || p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1])
                || !MapCell.IsInPhilippines(p[1], p[0])))
        {
            return false;
        }

        var legs = line.Zip(line.Skip(1), (a, b) => Metres(a, b)).ToList();
        var length = legs.Sum();
        if (length < MinMetres || length > MaxMetres)
        {
            return false;
        }

        // Walk half the length along the line.
        var left = length / 2;
        for (var i = 0; i < legs.Count; i++)
        {
            if (left <= legs[i] || i == legs.Count - 1)
            {
                var share = legs[i] == 0 ? 0 : Math.Min(1, left / legs[i]);
                middle = new Coordinate(
                    line[i][0] + (line[i + 1][0] - line[i][0]) * share,
                    line[i][1] + (line[i + 1][1] - line[i][1]) * share);
                return true;
            }

            left -= legs[i];
        }

        return false;
    }

    private static double Metres(double[] a, double[] b)
    {
        const double EarthRadius = 6_371_000;
        var latitude = (a[1] + b[1]) / 2 * Math.PI / 180;
        var dx = (b[0] - a[0]) * Math.PI / 180 * Math.Cos(latitude) * EarthRadius;
        var dy = (b[1] - a[1]) * Math.PI / 180 * EarthRadius;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private sealed record StreetInput(string? Key, string? Name, List<double[]>? Line);
}
