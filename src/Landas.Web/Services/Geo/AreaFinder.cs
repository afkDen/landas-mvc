using Landas.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Geo;

/// <summary>Finds which area a spot on the map is in.</summary>
public interface IAreaFinder
{
    /// <summary>The code of the smallest area around the spot, or null outside every area we know.</summary>
    Task<string?> FindCodeAsync(double latitude, double longitude, CancellationToken cancellationToken = default);
}

public class AreaFinder(ApplicationDbContext db) : IAreaFinder
{
    public async Task<string?> FindCodeAsync(double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        var spot = GeoShapes.Point(longitude, latitude);
        var areas = await db.Areas.AsNoTracking()
            .Where(a => a.Boundary != null && a.Boundary.Contains(spot))
            .Select(a => new { a.Code, a.Level, a.IsDemo })
            .ToListAsync(cancellationToken);

        // The demo area lies inside a real city. It wins, so the demo staff can act on reports made there.
        return areas.OrderByDescending(a => a.IsDemo).ThenByDescending(a => a.Level).FirstOrDefault()?.Code;
    }
}
