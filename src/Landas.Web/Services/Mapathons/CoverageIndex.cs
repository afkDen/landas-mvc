using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Landas.Web.Services.Mapathons;

/// <summary>How much is known about the streets of one city or town. <c>Level</c> is "well", "partly" or "not".</summary>
public sealed record CoverageArea(string Id, string Name, string? Region, string Level, double Share);

/// <summary>The published list of cities and towns with how well their streets are checked.</summary>
public sealed partial record CoverageIndex(string ExtractDate, IReadOnlyList<CoverageArea> Areas)
{
    private static readonly string[] Levels = ["well", "partly", "not"];

    /// <summary>
    /// Reads <c>coverage.json</c>: a table with the columns id, name, bbox, level and checked, and optionally region,
    /// psgc and type. Rows without a known level are skipped. Throws <see cref="FormatException"/> for any other file.
    /// </summary>
    public static CoverageIndex Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.GetProperty("format").GetString() != "landas-coverage")
            {
                throw new FormatException("This is not a coverage file.");
            }

            var table = root.GetProperty("cities");
            var columns = table.GetProperty("columns").EnumerateArray().Select(c => c.GetString() ?? "").ToList();
            int Column(string name) => columns.IndexOf(name);
            int id = Column("id"), name = Column("name"), level = Column("level"), share = Column("checked");
            int region = Column("region"), psgc = Column("psgc"), type = Column("type");
            if (new[] { id, name, level, share }.Contains(-1))
            {
                throw new FormatException("The coverage file has no table of cities.");
            }

            var areas = new List<CoverageArea>();
            foreach (var row in table.GetProperty("rows").EnumerateArray())
            {
                var cells = row.EnumerateArray().ToList();
                var areaId = Text(cells, id) ?? "";
                var areaLevel = Text(cells, level) ?? "";

                // A way listed with no type and no government code is a facility, not a place.
                var isFacility = areaId.StartsWith('w') && Text(cells, type) is null && !GovernmentCode().IsMatch(Text(cells, psgc) ?? "");
                if (isFacility || !Levels.Contains(areaLevel) || Text(cells, name) is not { Length: > 0 } areaName)
                {
                    continue;
                }

                areas.Add(new CoverageArea(areaId, areaName, Text(cells, region), areaLevel, Number(cells, share)));
            }

            return new CoverageIndex(root.TryGetProperty("extract_date", out var date) ? date.GetString() ?? "" : "", areas);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException("The coverage file could not be read.", exception);
        }
    }

    /// <summary>
    /// Areas whose name or region contains the text, ignoring capitals and accents ("Paranaque" finds "Parañaque").
    /// Checked cities come first.
    /// </summary>
    public PagedList<CoverageArea> Search(string? query, int page)
    {
        var words = PlainText.Clean(query);
        var matches = Areas
            .Where(a => words is null || Contains(a.Name, words) || (a.Region is not null && Contains(a.Region, words)))
            .OrderBy(a => Array.IndexOf(Levels, a.Level)).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        page = PagedList<CoverageArea>.Clamp(page, matches.Count);
        return PagedList<CoverageArea>.Of(
            matches.Skip((page - 1) * PagedList<CoverageArea>.PageSize).Take(PagedList<CoverageArea>.PageSize).ToList(), page, matches.Count);
    }

    private static bool Contains(string text, string part) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, part, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static string? Text(List<JsonElement> cells, int column) =>
        column >= 0 && column < cells.Count && cells[column].ValueKind == JsonValueKind.String ? cells[column].GetString() : null;

    private static double Number(List<JsonElement> cells, int column) =>
        column >= 0 && column < cells.Count && cells[column].ValueKind == JsonValueKind.Number ? cells[column].GetDouble() : 0;

    [GeneratedRegex("^[0-9]{9,10}$")]
    private static partial Regex GovernmentCode();
}
