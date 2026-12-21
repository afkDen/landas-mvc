using System.Text.RegularExpressions;

namespace Landas.Web.Services.Mapathons;

/// <summary>
/// The name of one stretch of street on the map, such as "w914968159:5-6": the way, then the first and last point of
/// the stretch. The map and the street checks use the same key, so it always names the same piece of street.
/// </summary>
public static partial class StreetKey
{
    public const int MaxLength = 64;

    /// <summary>True for a well-formed key whose end comes after its start.</summary>
    public static bool IsValid(string? key)
    {
        if (key is null || key.Length > MaxLength)
        {
            return false;
        }

        var match = Pattern().Match(key);
        return match.Success && int.Parse(match.Groups[3].Value) > int.Parse(match.Groups[2].Value);
    }

    [GeneratedRegex(@"^w([0-9]{1,13}):([0-9]{1,6})-([0-9]{1,6})\z")]
    private static partial Regex Pattern();
}
