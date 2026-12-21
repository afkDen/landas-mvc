namespace Landas.Web.Services.Weather;

/// <summary>What the map screens are told about one cell. <see cref="Rain"/> is null when nobody knows.</summary>
/// <param name="Source">What decided it: "override" (an active notice), "weather" or "none".</param>
public sealed record WeatherReport(
    string Cell,
    bool? Rain,
    bool Heavy,
    string Source,
    DateTimeOffset? ObservedAt,
    WeatherOverride? Override,
    IReadOnlyList<FloodSpot> Floods)
{
    /// <summary>An active notice wins over the reading.</summary>
    public static WeatherReport From(string cell, WeatherReading? reading, AreaNotices notices) => (notices.Override, reading) switch
    {
        ({ } set, _) => new(cell, true, set.Mode != "rain" || reading?.Heavy == true, "override", reading?.ObservedAt, set, notices.Floods),
        (null, not null) => new(cell, reading.Rain, reading.Heavy, "weather", reading.ObservedAt, null, notices.Floods),
        _ => new(cell, null, false, "none", null, null, notices.Floods),
    };
}

/// <summary>Someone responsible for the area turned rain on. Mode is "rain", "typhoon" or "flood"; By is "lgu" or "moderator".</summary>
public sealed record WeatherOverride(string Mode, string By, DateTimeOffset Until);

/// <summary>A flood people reported, moved to a coarse grid so it does not show where they stood.</summary>
public sealed record FloodSpot(double Lon, double Lat);
