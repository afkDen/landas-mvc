using System.Globalization;
using System.Text;
using Landas.Web.Localization;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Services.Console;

/// <summary>Writes the evidence as a table for a spreadsheet.</summary>
public static class EvidenceCsv
{
    public static byte[] Write(Evidence evidence, IStringLocalizer text)
    {
        var lines = new List<string>
        {
            CsvText.Row(text["console_export_label"]),
            CsvText.Row(text["console_export_title", new { area = evidence.Area.Name }])
        };
        if (evidence.Area.IsDemo)
        {
            lines.Add(CsvText.Row(text["console_export_demo"]));
        }

        lines.Add(CsvText.Row(text["console_export_made", new { date = evidence.MadeAt.ToPhilippineDate(), id = evidence.FileNumber }]));
        lines.Add("");
        lines.Add(CsvText.Row(text["console_export_barriers"]));
        lines.Add(CsvText.Row(
            text["console_export_col_problem"], text["console_export_col_place"], text["console_col_area"],
            text["console_export_col_where"], text["console_export_col_confirmed"], text["console_export_col_stage"],
            text["console_plan_date"], text["console_export_col_note"]));
        lines.AddRange(evidence.Barriers.Select(b => CsvText.Row(
            b.Kind.Name(), b.Station, b.AreaName, Coordinates(b.Latitude, b.Longitude),
            b.ConfirmedAt is { } confirmed ? PhilippineTime.DayOf(confirmed).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            text[ConsoleWords.StageKey(b.Stage)], b.PlannedFor?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), b.Note)));
        if (evidence.Barriers.Count == 0)
        {
            lines.Add(CsvText.Row(text["console_export_no_barriers"]));
        }

        lines.Add("");
        lines.Add(CsvText.Row(text["console_export_areas"]));
        lines.Add(CsvText.Row(
            text["console_export_col_place"], text["console_export_col_people"], text["console_export_col_common"],
            text["console_export_col_box"]));
        lines.AddRange(evidence.BusyAreas.Select(s => CsvText.Row(
            s.Station, s.Area.People.ToString(CultureInfo.InvariantCulture), s.Kind.Name(),
            string.Create(CultureInfo.InvariantCulture, $"{s.Area.West} {s.Area.South} {s.Area.East} {s.Area.North}"))));
        lines.Add(CsvText.Row(text["console_export_hidden", new { count = evidence.Hidden }]));
        lines.Add(CsvText.Row(text["console_export_privacy"]));

        // The byte order mark tells spreadsheet programs to read names such as Parañaque correctly.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(CsvText.Join(lines))];
    }

    public static string Coordinates(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"{latitude:0.00000}, {longitude:0.00000}");
}
