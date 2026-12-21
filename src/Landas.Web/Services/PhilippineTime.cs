namespace Landas.Web.Services;

/// <summary>Clock times and calendar days in the Philippines (UTC+8, no daylight saving).</summary>
public static class PhilippineTime
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static DateOnly Today(TimeProvider time) => DayOf(time.GetUtcNow());

    public static DateTimeOffset ClockOf(DateTimeOffset moment) => moment.ToOffset(Offset);

    public static DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(ClockOf(moment).DateTime);

    /// <summary>The moment a day starts.</summary>
    public static DateTimeOffset StartOf(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), Offset);

    /// <summary>The last second of a day.</summary>
    public static DateTimeOffset EndOf(DateOnly day) => StartOf(day.AddDays(1)).AddSeconds(-1);
}
