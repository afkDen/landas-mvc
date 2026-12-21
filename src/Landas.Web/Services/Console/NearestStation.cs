using Landas.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

/// <summary>
/// Gives a spot a name people know: the closest train station, when one is within a walk. We keep no street names on
/// the server, so this is the plainest name it has.
/// </summary>
public class NearestStation(ApplicationDbContext db)
{
    private const double MaxMeters = 1500;
    private const double MetersPerDegree = 111_320;

    private List<(string Name, double Latitude, double Longitude)>? _stations;

    /// <summary>Reads the stations once per request. Call it before <see cref="Find"/>.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_stations is not null)
        {
            return;
        }

        var rows = await db.Stations.AsNoTracking()
            .Select(s => new { s.Name, s.LineName, s.Location })
            .ToListAsync(cancellationToken);
        _stations = [.. rows.Select(s => ($"{s.Name} ({s.LineName})", s.Location.Y, s.Location.X))];
    }

    public string? Find(double latitude, double longitude)
    {
        var closest = _stations!
            .Select(s => (s.Name, Meters: Distance(s.Latitude, s.Longitude, latitude, longitude)))
            .OrderBy(s => s.Meters)
            .FirstOrDefault();
        return closest.Name is not null && closest.Meters <= MaxMeters ? closest.Name : null;
    }

    /// <summary>Flat-earth distance. Good to about a meter over the few kilometers used here.</summary>
    private static double Distance(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        var north = (latitude1 - latitude2) * MetersPerDegree;
        var east = (longitude1 - longitude2) * MetersPerDegree * Math.Cos(latitude1 * Math.PI / 180);
        return Math.Sqrt((north * north) + (east * east));
    }
}
