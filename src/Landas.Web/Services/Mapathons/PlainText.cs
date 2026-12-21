using System.Globalization;
using System.Text;

namespace Landas.Web.Services.Mapathons;

/// <summary>Cleans text a person typed or a phone sent before it is stored.</summary>
public static class PlainText
{
    /// <summary>
    /// Normal form, no control or direction-changing characters, single spaces, trimmed. Null when nothing is left.
    /// </summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var letter in text.Normalize(NormalizationForm.FormC))
        {
            var category = char.GetUnicodeCategory(letter);
            var isHidden = category is UnicodeCategory.Control or UnicodeCategory.Format;
            builder.Append(isHidden || char.IsWhiteSpace(letter) ? ' ' : letter);
        }

        var clean = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length == 0 ? null : clean;
    }
}
