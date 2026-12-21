using System.Text.Json;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Mapathons;
using NetTopologySuite.Geometries;

namespace Landas.Web.Models.ViewModels;

/// <summary>
/// The settings a map part reads from <c>data-props</c>. The page works without the map, so these only describe
/// what to draw: the "view" part shows an area and streets, the "area" part lets a person draw an area into a form field.
/// </summary>
public static class MapParts
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>A map that shows the place of a mapathon, with its streets drawn in the colour of how far each one is.</summary>
    public static string ViewOf(MultiPolygon area, IEnumerable<StreetRow>? streets = null) =>
        Serialize(new[] { Item("area", "ok", MapathonShape.ToGeoJson(area)) }
            .Concat((streets ?? []).Where(s => s.Line is not null).Select(s => Item(s.Id.ToString(), ToneOf(s.Status), LineToGeoJson(s.Line!)))));

    /// <summary>A map for one street to check: the place, with the street picked out.</summary>
    public static string ViewOf(MultiPolygon area, Guid streetId, LineString? street) =>
        Serialize(new[] { Item("area", "ok", MapathonShape.ToGeoJson(area)) }
            .Concat(street is null ? [] : [Item(streetId.ToString(), "warn", LineToGeoJson(street))]));

    /// <summary>A map for drawing an area. The drawn polygon is written into the field called <paramref name="field"/>.</summary>
    public static string DrawArea(string field, int maxSquareKm, MultiPolygon? outline = null) =>
        JsonSerializer.Serialize(
            new { input = field, maxKm2 = maxSquareKm, outline = outline is null ? null : MapathonShape.ToGeoJson(outline) }, Options);

    private static string ToneOf(StreetTaskStatus status) => status switch
    {
        StreetTaskStatus.Agreed or StreetTaskStatus.Resolved => "ok",
        StreetTaskStatus.Disputed => "warn",
        _ => "plain"
    };

    private static object Item(string id, string tone, object geometry) => new { id, tone, geometry };

    private static string Serialize(IEnumerable<object> items) => JsonSerializer.Serialize(new { items }, Options);

    private static object LineToGeoJson(LineString line) => new
    {
        type = "LineString",
        coordinates = line.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray()
    };
}
