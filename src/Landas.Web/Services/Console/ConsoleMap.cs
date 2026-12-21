using System.Text.Json;

namespace Landas.Web.Services.Console;

/// <summary>
/// The settings of a map on a console page. Each thing on the map has the id of a row on the page
/// (<c>data-map-id</c>), so choosing one shows the other.
/// </summary>
public static class ConsoleMap
{
    public static string ForBarriers(IEnumerable<BarrierItem> barriers) => ToJson(barriers.Select(b => new
    {
        Id = b.ReportId,
        Tone = ConsoleWords.MapTone(b.Stage),
        Lat = b.Latitude,
        Lng = b.Longitude
    }));

    public static string ForBusyAreas(IEnumerable<NamedBusyArea> busyAreas) => ToJson(busyAreas.Select(b => new
    {
        b.Area.Id,
        Tone = "plain",
        Geometry = new { Type = "Polygon", Coordinates = new[] { Corners(b.Area) } }
    }));

    private static double[][] Corners(BusyArea area) =>
    [
        [area.West, area.South], [area.East, area.South], [area.East, area.North], [area.West, area.North], [area.West, area.South]
    ];

    private static string ToJson<T>(IEnumerable<T> items) => JsonSerializer.Serialize(new { items, fill = true }, JsonSerializerOptions.Web);
}
