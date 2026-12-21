using System.Text;

namespace Landas.Web.Services.Mapathons;

/// <summary>Writes CSV that is safe to open in a spreadsheet.</summary>
public static class CsvText
{
    /// <summary>
    /// One field. Text that starts with = + - @ or a tab or return would run as a formula in a spreadsheet, so it gets
    /// a leading apostrophe. Fields with a comma, quote or line break are quoted.
    /// </summary>
    public static string Field(string? value)
    {
        value ??= "";
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    public static string Row(IEnumerable<string?> fields) => string.Join(',', fields.Select(Field));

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
