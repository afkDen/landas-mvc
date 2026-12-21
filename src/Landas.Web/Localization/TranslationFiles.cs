using System.Globalization;
using System.Text.Json;

namespace Landas.Web.Localization;

/// <summary>Reads Resources/en.json and Resources/fil.json once and finds a text by its key.</summary>
public class TranslationFiles
{
    private readonly Dictionary<string, JsonElement> _english;
    private readonly Dictionary<string, JsonElement> _filipino;

    public TranslationFiles(IWebHostEnvironment environment)
    {
        var folder = Path.Combine(environment.ContentRootPath, "Resources");
        _english = Read(Path.Combine(folder, "en.json"));
        _filipino = Read(Path.Combine(folder, "fil.json"));
    }

    public IEnumerable<string> Keys => _english.Keys;

    /// <summary>Finds the text in the language of the page. English is the fallback. Null when the key is unknown.</summary>
    public JsonElement? Find(string key)
    {
        if (IsFilipino && _filipino.TryGetValue(key, out var filipino))
        {
            return filipino;
        }

        return _english.TryGetValue(key, out var english) ? english : null;
    }

    public static bool IsFilipino => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fil";

    private static Dictionary<string, JsonElement> Read(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)
            ?? throw new InvalidOperationException($"{path} has no texts.");
    }
}
