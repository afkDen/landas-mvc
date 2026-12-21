using System.Text;

namespace Landas.Web.Services;

/// <summary>Writes CSV that is safe to open in a spreadsheet.</summary>
public static class CsvText
{
    /// <summary>
    /// One field. A spreadsheet runs text that starts with = + - @ or a tab or return as a formula, also after spaces, so
    /// it gets a leading apostrophe and stays text. Fields with a comma, quote or line break are quoted.
    /// </summary>
    public static string Field(string? value)
    {
        value ??= "";
        if (value.TrimStart(' ') is ['=' or '+' or '-' or '@' or '\t' or '\r', ..])
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    public static string Row(params IEnumerable<string?> fields) => string.Join(',', fields.Select(Field));

    /// <summary>The lines joined with CRLF, as spreadsheets expect.</summary>
    public static string Join(IEnumerable<string> rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            text.Append(row).Append("\r\n");
        }

        return text.ToString();
    }
}
