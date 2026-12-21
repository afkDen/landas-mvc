namespace Landas.Web.Services.Console;

/// <summary>A report as the grid counts it.</summary>
public sealed record Sighting(Guid ReportId, string KindCode, double Latitude, double Longitude);

/// <summary>A person who reported a problem or said it is still there.</summary>
public sealed record Witness(Guid ReportId, Guid UserId);

/// <summary>A square on the map where many people met problems.</summary>
/// <param name="People">Rounded to 5, never the exact number.</param>
/// <param name="Level">1 for some, 2 for many, 3 for the most. The same cut-offs in every city.</param>
public sealed record BusyArea(string Id, double West, double South, double East, double North, int People, int Level, string KindCode);

/// <param name="Hidden">How many squares had too few people to show.</param>
public sealed record BusyAreaResult(IReadOnlyList<BusyArea> Areas, int Hidden);

/// <summary>
/// Counts different people per map square. A square with fewer than five is held back, because a small number next to a
/// place could point at one person.
/// </summary>
public static class BusyAreas
{
    public const int MinPeople = 5;

    /// <summary>One fixed grid for everyone, about 270 meters a side.</summary>
    public const double SquareDegrees = 0.0025;

    public static BusyAreaResult Count(IEnumerable<Sighting> sightings, IEnumerable<Witness> witnesses)
    {
        var peopleByReport = witnesses.ToLookup(w => w.ReportId, w => w.UserId);
        var areas = new List<BusyArea>();
        var hidden = 0;
        foreach (var square in sightings.GroupBy(s => (X: Square(s.Longitude), Y: Square(s.Latitude))))
        {
            var people = square.SelectMany(s => peopleByReport[s.ReportId]).Distinct().Count();
            if (people < MinPeople)
            {
                hidden++;
                continue;
            }

            var mostCommon = square.GroupBy(s => s.KindCode).OrderByDescending(k => k.Count()).ThenBy(k => k.Key).First().Key;
            var rounded = RoundPeople(people);
            areas.Add(new BusyArea(
                $"{square.Key.X}:{square.Key.Y}",
                Edge(square.Key.X), Edge(square.Key.Y), Edge(square.Key.X + 1), Edge(square.Key.Y + 1),
                rounded, LevelOf(rounded), mostCommon));
        }

        return new BusyAreaResult([.. areas.OrderByDescending(a => a.People).ThenBy(a => a.Id)], hidden);
    }

    /// <summary>To the nearest 5, and never below the smallest number shown.</summary>
    public static int RoundPeople(int people) =>
        Math.Max(MinPeople, (int)Math.Round(people / 5.0, MidpointRounding.AwayFromZero) * 5);

    public static int LevelOf(int roundedPeople) => roundedPeople switch
    {
        >= 30 => 3,
        >= 15 => 2,
        _ => 1
    };

    private static int Square(double degrees) => (int)Math.Floor(degrees / SquareDegrees);

    private static double Edge(int square) => Math.Round(square * SquareDegrees, 6);
}
