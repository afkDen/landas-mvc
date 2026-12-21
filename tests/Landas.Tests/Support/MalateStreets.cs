using System.Text.Json;
using Landas.Web.Services.Geo;
using NetTopologySuite.Geometries;

namespace Landas.Tests.Support;

/// <summary>A few real streets of Malate, Manila, with their lines, for the mapathon tests.</summary>
public static class MalateStreets
{
    public sealed record Street(string Key, string Name, double[][] Line);

    public static readonly IReadOnlyList<Street> All =
    [
        new("w914968159:5-6", "A. Mabini Street", [[120.983904, 14.572015], [120.983635, 14.572658]]),
        new("w904270302:0-2", "General Malvar Street", [[120.983904, 14.572015], [120.984569, 14.572354], [120.984837, 14.57249]]),
        new("w923243107:0-1", "M. Adriatico Street", [[120.984837, 14.57249], [120.985132, 14.571956]]),
        new("w154835590:0-3", "Jorge Bocobo Street", [[120.986648, 14.570644], [120.986002, 14.571813], [120.985733, 14.572295], [120.985575, 14.572585]]),
        new("w914968158:8-9", "M. H. del Pilar Street", [[120.983383, 14.571009], [120.983755, 14.570184]]),
        new("w128403262:0-1", "Sinagoga Street", [[120.984167, 14.571364], [120.983371, 14.571036]]),
        new("w38744087:0-3", "Alonzo Street", [[120.985733, 14.572295], [120.985132, 14.571956], [120.984632, 14.571702], [120.984115, 14.571497]]),
        new("w920644270:4-6", "Nakpil Street", [[120.986288, 14.571961], [120.986002, 14.571813], [120.985388, 14.571491]])
    ];

    /// <summary>The box the streets sit in.</summary>
    public const double West = 120.983, South = 14.5695, East = 120.987, North = 14.573;

    public static MultiPolygon Area() => GeoShapes.MultiPolygon([[[[West, South], [East, South], [East, North], [West, North], [West, South]]]]);

    /// <summary>The street list a phone would send, with the first <paramref name="count"/> streets.</summary>
    public static string Json(int count = 3) => Json(All.Take(count));

    public static string Json(IEnumerable<Street> streets) =>
        JsonSerializer.Serialize(streets.Select(s => new { key = s.Key, name = s.Name, line = s.Line }));
}
