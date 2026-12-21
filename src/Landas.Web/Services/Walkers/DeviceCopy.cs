using System.Text.Json;
using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Walkers;

/// <summary>
/// What a phone kept before its owner had an account: places, home and work, and walking needs. It is read from the
/// JSON the page sends. Anything that does not look right is left out instead of failing the rest.
/// </summary>
public record DeviceCopy(
    IReadOnlyList<DevicePlace> Places,
    DevicePlace? Home,
    DevicePlace? Work,
    IReadOnlyList<DeviceNeeds> Needs,
    string? ActiveNeedsId)
{
    public const int MaxItems = 50;

    public static DeviceCopy Empty { get; } = new([], null, null, [], null);

    public static DeviceCopy Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Empty;
            }

            var places = Items(root, "places").Select(ReadPlace).OfType<DevicePlace>().ToList();
            var shortcuts = root.TryGetProperty("shortcuts", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;
            var needs = root.TryGetProperty("needs", out var n) && n.ValueKind == JsonValueKind.Object ? n : default;
            return new DeviceCopy(
                places,
                shortcuts.ValueKind == JsonValueKind.Object && shortcuts.TryGetProperty("home", out var home) ? ReadPlace(home) : null,
                shortcuts.ValueKind == JsonValueKind.Object && shortcuts.TryGetProperty("work", out var work) ? ReadPlace(work) : null,
                needs.ValueKind == JsonValueKind.Object ? Items(needs, "saved").Select(ReadNeeds).OfType<DeviceNeeds>().ToList() : [],
                needs.ValueKind == JsonValueKind.Object ? Text(needs, "id") : null);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Take(MaxItems)
            : [];

    private static DevicePlace? ReadPlace(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Text(e, "name") is not { Length: > 0 } name
            || Number(e, "lat") is not { } lat || Number(e, "lon") is not { } lon)
        {
            return null;
        }

        return new DevicePlace(name, Text(e, "area"), Text(e, "kind"), Text(e, "id"), lat, lon);
    }

    private static DeviceNeeds? ReadNeeds(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Text(e, "id") is not { } id || Text(e, "name") is not { } name
            || !e.TryGetProperty("limits", out var l) || l.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var walkingBase = WalkingStandards.All.Cast<WalkingBase?>().FirstOrDefault(b => WalkingStandards.WireName(b!.Value) == Text(e, "base"));
        if (walkingBase is null || Number(l, "speedMps") is not { } speed || !l.TryGetProperty("stairsAllowed", out var stairs)
            || stairs.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        var missing = Text(e, "missingData") == "cautious" ? MissingDataChoice.Cautious : MissingDataChoice.Optimistic;
        var limits = new WalkingLimits(WholeNumber(l, "maxInclinePermille"), WholeNumber(l, "minWidthCm"), WholeNumber(l, "maxKerbMm"), stairs.GetBoolean(), speed);
        return new DeviceNeeds(id, name, walkingBase.Value, missing, limits);
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static int? WholeNumber(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var number) ? number : null;
}
