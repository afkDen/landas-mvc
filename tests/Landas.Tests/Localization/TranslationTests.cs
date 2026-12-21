using System.Text.Json;
using System.Text.RegularExpressions;

namespace Landas.Tests.Localization;

/// <summary>Keeps en.json and fil.json in step, and catches a key or icon that a page misspells.</summary>
[TestFixture]
public partial class TranslationTests
{
    private static readonly string WebFolder = FindWebFolder();
    private Dictionary<string, JsonElement> _english = [];
    private Dictionary<string, JsonElement> _filipino = [];

    [OneTimeSetUp]
    public void ReadFiles()
    {
        _english = Read("en.json");
        _filipino = Read("fil.json");
    }

    [Test]
    public void BothLanguages_have_the_same_keys()
    {
        // Act and assert
        Assert.That(_filipino.Keys, Is.EquivalentTo(_english.Keys));
    }

    [Test]
    public void BothLanguages_use_the_same_inputs()
    {
        // Act
        var different = _english.Keys.Where(key => !InputsOf(_english[key]).SetEquals(InputsOf(_filipino[key])));

        // Assert
        Assert.That(different, Is.Empty);
    }

    [Test]
    public void No_text_is_empty()
    {
        // Act
        var empty = _english.Concat(_filipino).Where(text => text.Value.ToString().Trim().Length == 0).Select(text => text.Key);

        // Assert
        Assert.That(empty, Is.Empty);
    }

    [Test]
    public void Every_key_used_in_code_exists()
    {
        // Arrange
        var used = SourceFiles().SelectMany(file => KeyInCode().Matches(File.ReadAllText(file))
            .Select(match => (File: Path.GetFileName(file), Key: match.Groups[1].Value)));

        // Act
        var missing = used.Where(use => !_english.ContainsKey(use.Key)).Distinct();

        // Assert
        Assert.That(missing, Is.Empty);
    }

    [Test]
    public void Every_icon_used_in_a_view_is_in_the_sprite()
    {
        // Arrange
        var sprite = File.ReadAllText(Path.Combine(WebFolder, "wwwroot", "icons", "sprite.svg"));
        var used = SourceFiles().Where(file => file.EndsWith(".cshtml"))
            .SelectMany(file => IconInView().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .Distinct();

        // Act
        var missing = used.Where(icon => !sprite.Contains($"id=\"i-{icon}\""));

        // Assert
        Assert.That(missing, Is.Empty);
    }

    private static HashSet<string> InputsOf(JsonElement text) =>
        Input().Matches(text.ToString()).Select(match => match.Value).ToHashSet();

    private static Dictionary<string, JsonElement> Read(string file) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(Path.Combine(WebFolder, "Resources", file)))!;

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(WebFolder, "*.cs*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs") || file.EndsWith(".cshtml"))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static string FindWebFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Landas.sln")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "src", "Landas.Web");
    }

    [GeneratedRegex(@"\{\w+\}")]
    private static partial Regex Input();

    [GeneratedRegex("""(?:\bT\[|\btext\[|ErrorMessage = |Display\(Name = |TempData\["\w+"\] = |=> )"([a-z0-9]+_[a-z0-9_]+)["]""")]
    private static partial Regex KeyInCode();

    [GeneratedRegex("""(?:<icon name|\bicon)="([a-z0-9-]+)["]""")]
    private static partial Regex IconInView();
}
