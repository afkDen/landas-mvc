using System.Globalization;
using System.Text.RegularExpressions;

namespace Landas.Web.Services.Geo;

/// <summary>
/// One square of the coarse map grid, 0.1 degrees wide (about 11 km). The map screens ask for a cell such as
/// "145_1209", never for a position, so the server does not learn where a person is.
/// </summary>
public sealed partial record MapCell
{
    private const double Size = 0.1;
    private const double MinLongitude = 116.9, MinLatitude = 4.5, MaxLongitude = 126.7, MaxLatitude = 21.2;

    private MapCell(int row, int column)
    {
        double south = row * Size, west = column * Size;
        Id = string.Create(CultureInfo.InvariantCulture, $"{row}_{column}");
        Latitude = Math.Round(south + Size / 2, 2);
        Longitude = Math.Round(west + Size / 2, 2);
        South = Math.Round(south, 2);
        West = Math.Round(west, 2);
        North = Math.Round(south + Size, 2);
        East = Math.Round(west + Size, 2);
    }

    public string Id { get; }

    /// <summary>The middle of the cell.</summary>
    public double Latitude { get; }
    public double Longitude { get; }
    public double West { get; }
    public double South { get; }
    public double East { get; }
    public double North { get; }

    /// <summary>The cell a position falls in, or null outside the Philippines.</summary>
    public static MapCell? At(double latitude, double longitude)
    {
        if (!IsInPhilippines(latitude, longitude))
        {
            return null;
        }

        // 14.5 / 0.1 comes out a little under 145, so a tiny nudge keeps it in row 145.
        return new MapCell((int)Math.Floor(latitude / Size + 1e-9), (int)Math.Floor(longitude / Size + 1e-9));
    }

    /// <summary>Reads a cell id from a request, or null when it is malformed or outside the Philippines.</summary>
    public static MapCell? Parse(string? id)
    {
        var match = IdPattern().Match(id ?? "");
        if (!match.Success)
        {
            return null;
        }

        var cell = new MapCell(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        return IsInPhilippines(cell.Latitude, cell.Longitude) ? cell : null;
    }

    /// <summary>True inside the box around the Philippines.</summary>
    public static bool IsInPhilippines(double latitude, double longitude) =>
        latitude is >= MinLatitude and <= MaxLatitude && longitude is >= MinLongitude and <= MaxLongitude;

    [GeneratedRegex(@"^([0-9]{2,3})_([0-9]{4})\z")]
    private static partial Regex IdPattern();
}
