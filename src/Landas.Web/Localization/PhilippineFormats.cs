using System.Globalization;

namespace Landas.Web.Localization;

/// <summary>Shows stored UTC times as Philippine time (UTC+8, no daylight saving) in the language of the page.</summary>
public static class PhilippineFormats
{
    private static readonly TimeSpan PhilippineOffset = TimeSpan.FromHours(8);

    /// <summary>"December 21, 2026"</summary>
    public static string ToPhilippineDate(this DateTimeOffset time) =>
        time.ToOffset(PhilippineOffset).ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);

    /// <summary>"December 21, 2026, 3:05 PM"</summary>
    public static string ToPhilippineDateTime(this DateTimeOffset time) =>
        time.ToOffset(PhilippineOffset).ToString("MMMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>The calendar day in the Philippines.</summary>
    public static DateOnly ToPhilippineDay(this DateTimeOffset time) =>
        DateOnly.FromDateTime(time.ToOffset(PhilippineOffset).DateTime);

    /// <summary>A calendar day without a time, such as a planned date: "December 21, 2026".</summary>
    public static string ToLongPhilippineDate(this DateOnly day) => day.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);
}
