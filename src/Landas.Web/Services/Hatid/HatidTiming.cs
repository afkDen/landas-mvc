using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Hatid;

/// <summary>Why the walker is asked "Are you OK?", or what their contacts are told.</summary>
public enum HatidAlert
{
    Stop,
    Overdue
}

/// <param name="Ask">What the walker is asked about now, if anything.</param>
/// <param name="TellAt">When contacts see it if the walker does not answer.</param>
/// <param name="Alert">What contacts see now, if anything.</param>
public sealed record HatidCheckIn(HatidAlert? Ask, DateTimeOffset? TellAt, HatidAlert? Alert);

/// <summary>
/// When a shared walk asks for a check-in and when it ends. The walker is always asked first; contacts see it only
/// after five minutes without an answer.
/// </summary>
public static class HatidTiming
{
    /// <summary>Longest share, whatever the walk.</summary>
    public static readonly TimeSpan LongestShare = TimeSpan.FromHours(6);

    /// <summary>A share stays open this long after the arrival time and the grace.</summary>
    public static readonly TimeSpan AfterArrival = TimeSpan.FromHours(1);

    /// <summary>How long a link can still say how the walk ended.</summary>
    public static readonly TimeSpan EndedNote = TimeSpan.FromHours(24);

    /// <summary>"I'm OK" and "Add 15 minutes".</summary>
    public static readonly TimeSpan Snooze = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan TimeToAnswer = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan StillBeforeAsking = TimeSpan.FromMinutes(10);

    /// <summary>Shorter stops, such as a red light, are not noted at all.</summary>
    public static readonly TimeSpan ShortStop = TimeSpan.FromMinutes(2);
    public const int DefaultGraceSeconds = 600;

    public static DateTimeOffset ExpiryFor(DateTimeOffset createdAt, DateTimeOffset arriveBy, int graceSeconds)
    {
        var afterArrival = arriveBy.AddSeconds(graceSeconds) + AfterArrival;
        var longest = createdAt + LongestShare;
        return afterArrival < longest ? afterArrival : longest;
    }

    public static HatidCheckIn CheckIn(HatidShare share, DateTimeOffset now)
    {
        // Answering moves both starting points past the snooze, so an old "told" time no longer counts.
        var lateFrom = Later((share.DeadlineAt ?? share.ExpiresAt).AddSeconds(share.GraceSeconds), share.SnoozeUntil);
        DateTimeOffset? stoppedFrom = share.StillSince is { } since ? Later(since + StillBeforeAsking, share.SnoozeUntil) : null;

        var late = now >= lateFrom;
        var stopped = now >= stoppedFrom;
        var lateShown = late && (share.OverdueToldAt >= lateFrom || now >= lateFrom + TimeToAnswer);
        var stopShown = stopped && (share.StopToldAt >= stoppedFrom || now >= stoppedFrom + TimeToAnswer);

        return new HatidCheckIn(
            late ? HatidAlert.Overdue : stopped ? HatidAlert.Stop : null,
            late ? lateFrom + TimeToAnswer : stopped ? stoppedFrom + TimeToAnswer : null,
            lateShown ? HatidAlert.Overdue : stopShown ? HatidAlert.Stop : null);
    }

    private static DateTimeOffset Later(DateTimeOffset time, DateTimeOffset? other) => other > time ? other.Value : time;
}
