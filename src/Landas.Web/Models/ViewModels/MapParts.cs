using System.Text.Json;
using Landas.Web.Services.Mapathons;
using NetTopologySuite.Geometries;

namespace Landas.Web.Models.ViewModels;

/// <summary>
/// The settings a map part reads from <c>data-props</c>. The page works without the map, so these only describe
/// what to draw: the "view" part shows an area, the "area" part lets a person draw one into a form field.
/// </summary>
public static class MapParts
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>A map that shows one area, such as the place of a mapathon.</summary>
    public static string ViewOf(MultiPolygon area) =>
        JsonSerializer.Serialize(new { items = new[] { new { id = "area", tone = "ok", geometry = MapathonShape.ToGeoJson(area) } } }, Options);

    /// <summary>A map for drawing an area. The drawn polygon is written into the field called <paramref name="field"/>.</summary>
    public static string DrawArea(string field, int maxSquareKm, MultiPolygon? outline = null) =>
        JsonSerializer.Serialize(
            new { input = field, maxKm2 = maxSquareKm, outline = outline is null ? null : MapathonShape.ToGeoJson(outline) }, Options);
}
