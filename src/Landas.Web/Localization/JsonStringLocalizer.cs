using System.Collections;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Localization;

/// <summary>
/// Gives the words of a page in English or Filipino. Use <c>T["key"]</c>, or <c>T["key", new { count = 3 }]</c> when
/// the text has inputs such as {count}. Plain values fill {0}, {1} in order, which is what Data Annotations send.
/// </summary>
public class JsonStringLocalizer(TranslationFiles files) : IStringLocalizer
{
    public LocalizedString this[string name] => this[name, []];

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var entry = files.Find(name);
            if (entry is null)
            {
                return new LocalizedString(name, name, resourceNotFound: true);
            }

            var inputs = ReadInputs(arguments);
            return new LocalizedString(name, FillIn(ChooseText(entry.Value, inputs), inputs));
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => files.Keys.Select(key => this[key]);

    /// <summary>Turns <c>new { count = 3 }</c>, a dictionary, or a list of values into names and values.</summary>
    private static Dictionary<string, object?> ReadInputs(object[] arguments)
    {
        if (arguments.Length == 1 && arguments[0] is IDictionary dictionary)
        {
            return dictionary.Keys.Cast<object>().ToDictionary(key => key.ToString()!, key => dictionary[key]);
        }

        var isAnonymousObject = arguments.Length == 1 && arguments[0]?.GetType().Namespace is null;
        if (isAnonymousObject && arguments[0] is not null)
        {
            return arguments[0].GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(arguments[0]));
        }

        return arguments.Select((value, index) => (value, index)).ToDictionary(x => x.index.ToString(CultureInfo.InvariantCulture), x => (object?)x.value);
    }

    /// <summary>
    /// Most texts are one sentence. A text that changes with a number has one sentence for each case:
    /// { "by": "count", "0": "...", "one": "...", "other": "..." }.
    /// </summary>
    private static string ChooseText(JsonElement entry, Dictionary<string, object?> inputs)
    {
        if (entry.ValueKind == JsonValueKind.String)
        {
            return entry.GetString()!;
        }

        var inputName = entry.GetProperty("by").GetString()!;
        var number = inputs.TryGetValue(inputName, out var value) ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : 0;

        if (entry.TryGetProperty(number.ToString(CultureInfo.InvariantCulture), out var exact))
        {
            return exact.GetString()!;
        }

        if (number == 1 && entry.TryGetProperty("one", out var one))
        {
            return one.GetString()!;
        }

        return entry.GetProperty("other").GetString()!;
    }

    private static string FillIn(string text, Dictionary<string, object?> inputs)
    {
        foreach (var (name, value) in inputs)
        {
            text = text.Replace("{" + name + "}", Convert.ToString(value, CultureInfo.CurrentCulture), StringComparison.Ordinal);
        }

        return text;
    }
}
