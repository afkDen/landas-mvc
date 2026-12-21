using System.Text.Json;

namespace Landas.Web.Services.Weather;

/// <summary>Rain over one map cell, as the weather service measured it.</summary>
public sealed record WeatherReading(bool Rain, bool Heavy, DateTimeOffset ObservedAt)
{
    /// <summary>From this rate the map plans for rain.</summary>
    public const double RainMillimetresPerHour = 0.5;

    /// <summary>The lower bound of PAGASA's yellow rainfall warning.</summary>
    public const double HeavyMillimetresPerHour = 7.5;

    // WMO weather codes. Drizzle (51 to 57) alone does not count as rain.
    private static readonly HashSet<int> RainCodes = [61, 63, 65, 66, 67, 80, 81, 82, 95, 96, 99];
    private static readonly HashSet<int> HeavyCodes = [65, 67, 82, 95, 96, 99];

    /// <summary>Reads the "current" part of an Open-Meteo answer, or null when it is not what their documents describe.</summary>
    public static WeatherReading? FromOpenMeteo(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object
            || !answer.TryGetProperty("current", out var current)
            || current.ValueKind != JsonValueKind.Object
            || Number(current, "time") is not { } time)
        {
            return null;
        }

        var millimetres = Number(current, "precipitation");
        var code = (int?)Number(current, "weather_code");
        if (millimetres is null && code is null)
        {
            return null;
        }

        var seconds = Number(current, "interval") is { } given and > 0 ? given : 900;
        var rate = (millimetres ?? 0) * 3600 / seconds;
        var rain = rate >= RainMillimetresPerHour || (code is { } wet && RainCodes.Contains(wet));
        var heavy = rate >= HeavyMillimetresPerHour || (code is { } storm && HeavyCodes.Contains(storm));
        return new WeatherReading(rain, heavy, DateTimeOffset.FromUnixTimeSeconds((long)time));
    }

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
