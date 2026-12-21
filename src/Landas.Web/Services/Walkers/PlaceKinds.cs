using Microsoft.AspNetCore.WebUtilities;

namespace Landas.Web.Services.Walkers;

/// <summary>The kinds of place a person can choose, with their words and icons, and the links that open a place on the map.</summary>
public static class PlaceKinds
{
    public static readonly string[] All =
        ["pin", "station", "stop", "hospital", "clinic", "pharmacy", "school", "market", "church", "park", "food", "shop", "landmark"];

    /// <summary>The text key of a kind. Kinds that came from search have a "search_kind_" text; a plain pin has its own.</summary>
    public static string TextKey(string kind) => kind == "pin" ? "saved_kind_pin" : $"search_kind_{kind}";

    public static string Icon(string kind) => kind switch { "station" => "station", "stop" => "jeepney", _ => "place" };

    /// <summary>The page of the map that shows this place. It carries the name and the spot, so it opens anywhere.</summary>
    public static string MapLink(SavedPlaceItem place) =>
        QueryHelpers.AddQueryString($"/place/{Uri.EscapeDataString(place.MapId)}", Details(place));

    /// <summary>The planner with this place as the goal.</summary>
    public static string DirectionsLink(SavedPlaceItem place)
    {
        var query = Details(place);
        query["to"] = place.MapId;
        return QueryHelpers.AddQueryString("/plan", query);
    }

    private static Dictionary<string, string?> Details(SavedPlaceItem place)
    {
        var details = new Dictionary<string, string?>
        {
            ["name"] = place.Name,
            ["kind"] = place.Kind,
            ["at"] = FormattableString.Invariant($"{place.Latitude:0.00000},{place.Longitude:0.00000}")
        };
        if (!string.IsNullOrEmpty(place.AreaName))
        {
            details["area"] = place.AreaName;
        }

        return details;
    }
}
