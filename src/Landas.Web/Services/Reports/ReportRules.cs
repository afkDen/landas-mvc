using Landas.Web.Models.Entities;
using Landas.Web.Services.Geo;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Reports;

/// <summary>The facts about a report that decide what happens to it next.</summary>
/// <param name="Lifespan">How long this kind of problem stays live. Null for permanent ones.</param>
public sealed record ReportState(
    ProblemTier Tier, ReportStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, bool TrustedOrigin, TimeSpan? Lifespan)
{
    public static ReportState Of(Report report) => new(
        report.Tier, report.Status, report.CreatedAt, report.ExpiresAt, report.TrustedOrigin, report.Kind!.Lifespan());
}

/// <summary>One stored answer, with how much it counts.</summary>
public sealed record CountedVote(VoteKind Kind, double Weight, DateTimeOffset At);

/// <summary>What a report becomes after an answer or a moderator's decision.</summary>
public sealed record NextState(ReportStatus Status, DateTimeOffset? ExpiresAt, bool Closed = false, bool Verified = false);

/// <summary>Whether an answer counts, and why not.</summary>
public enum VoteEligibility
{
    Counted,
    OwnReport,
    TooFar,
    Closed,

    /// <summary>The account is newer than a day or lost its trust.</summary>
    NoSay
}

/// <summary>What everyone may read about a report.</summary>
public enum PublicReportState
{
    Reported,
    Confirmed,
    Checking,
    Ended
}

/// <summary>
/// The life of a report: who may answer, when it is confirmed or closed, how long it stays, and what it does to the
/// reporter's trust. Nothing here touches the database, so every number can be tested on its own.
/// </summary>
public static class ReportRules
{
    /// <summary>"Still there" keeps a temporary problem live for at most this many lifespans after it was first seen.</summary>
    public const int ExtendLimit = 10;

    /// <summary>
    /// An answer counts from this close to the public place. That place is up to 16 m away from the real one, so everybody
    /// within 50 m of the problem has a say, and trying many positions finds no more than the public place.
    /// </summary>
    public const double ProximityMeters = 50 + 16;

    /// <summary>A new report this close to a live one of the same kind joins it.</summary>
    public const double TemporaryMergeMeters = 25;
    public const double PermanentMergeMeters = 15;

    /// <summary>A moderator may join two reports up to this far apart.</summary>
    public const double DuplicateMeters = 60;

    /// <summary>Weight of "gone" that closes a temporary problem. More when a trusted person reported it.</summary>
    public const double ClearNeeded = 1;
    public const double ClearNeededWhenTrusted = 2;

    /// <summary>Weight of "still there" that confirms a report from a new account.</summary>
    public const double ConfirmNeeded = 1;

    /// <summary>A permanent problem needs both this weight and this many people, to be confirmed or to be closed.</summary>
    public const double PermanentWeightNeeded = 2;
    public const int PermanentPeopleNeeded = 2;

    /// <summary>Flags hide a photo at this weight, from at least this many people.</summary>
    public const double FlagWeightNeeded = 2;
    public const int FlagPeopleNeeded = 2;

    /// <summary>A new account's answers count for nothing during its first day.</summary>
    public static readonly TimeSpan NewAccountAge = TimeSpan.FromDays(1);

    public const int KnownTrust = 5;
    public const int TrustedTrust = 50;

    /// <summary>Public places are rounded to this grid (about 20 m), so nobody can tell where the reporter stood.</summary>
    private const double PublicGridDegrees = 0.0002;

    public static TimeSpan? Lifespan(this ProblemKind kind) =>
        kind.LifespanHours is { } hours ? TimeSpan.FromHours(hours) : null;

    public static bool IsNewAccount(DateTimeOffset accountCreatedAt, DateTimeOffset now) => now - accountCreatedAt < NewAccountAge;

    /// <summary>How much a person's answer counts: 0, 0.5, 1 or 1.5.</summary>
    public static double VoteWeight(int trust, DateTimeOffset accountCreatedAt, DateTimeOffset now)
    {
        if (IsNewAccount(accountCreatedAt, now) || trust < 0)
        {
            return 0;
        }

        return trust switch
        {
            >= TrustedTrust => 1.5,
            >= KnownTrust => 1,
            _ => 0.5
        };
    }

    public static double FlagWeight(int trust, DateTimeOffset accountCreatedAt, DateTimeOffset now) =>
        IsNewAccount(accountCreatedAt, now) || trust < 0 ? 0.5 : 1;

    /// <summary>On the map right now.</summary>
    public static bool IsLive(ProblemTier tier, ReportStatus status, DateTimeOffset? expiresAt, DateTimeOffset now) =>
        tier == ProblemTier.Permanent
            ? status is ReportStatus.Pending or ReportStatus.Verified
            : status is ReportStatus.Open or ReportStatus.Unconfirmed or ReportStatus.Verified && expiresAt > now;

    /// <summary>The status a new report starts with.</summary>
    /// <param name="busyArea">Many unchecked reports arrived around this spot in a few minutes.</param>
    public static ReportStatus FirstStatus(ProblemTier tier, bool trustedReporter, bool busyArea)
    {
        if (busyArea && !trustedReporter)
        {
            return ReportStatus.Held;
        }

        if (tier == ProblemTier.Permanent)
        {
            return ReportStatus.Pending;
        }

        return trustedReporter ? ReportStatus.Open : ReportStatus.Unconfirmed;
    }

    public static double MergeMeters(ProblemTier tier) =>
        tier == ProblemTier.Permanent ? PermanentMergeMeters : TemporaryMergeMeters;

    public static VoteEligibility Eligibility(
        ReportState report, Guid? reporterId, Guid voterId, double metersAway, double weight, DateTimeOffset now)
    {
        if (reporterId == voterId)
        {
            return VoteEligibility.OwnReport;
        }

        if (!IsLive(report.Tier, report.Status, report.ExpiresAt, now))
        {
            return VoteEligibility.Closed;
        }

        // Written this way round so a broken position (NaN) is refused too.
        if (!(metersAway <= ProximityMeters))
        {
            return VoteEligibility.TooFar;
        }

        return weight > 0 ? VoteEligibility.Counted : VoteEligibility.NoSay;
    }

    /// <summary>One more lifespan from the answer. Never shorter than now, never past <see cref="ExtendLimit"/> lifespans.</summary>
    public static DateTimeOffset? ExtendedExpiry(ReportState report, DateTimeOffset answeredAt)
    {
        if (report.Lifespan is not { } lifespan)
        {
            return null;
        }

        var extended = answeredAt + lifespan;
        if (report.ExpiresAt > extended)
        {
            extended = report.ExpiresAt.Value;
        }

        var latest = report.CreatedAt + ExtendLimit * lifespan;
        return extended < latest ? extended : latest;
    }

    /// <summary>The answers that count. After a city office says a repair is done, only those given since then.</summary>
    public static List<CountedVote> CountedVotes(Report report)
    {
        var countFrom = report.Repair?.UpdatedAt ?? DateTimeOffset.MinValue;
        return [.. report.Votes.Where(v => v.CreatedAt >= countFrom).Select(v => new CountedVote(v.Kind, v.Weight, v.CreatedAt))];
    }

    /// <summary>
    /// The state after an answer. <paramref name="votes"/> holds every counted answer, one per person, including the
    /// new one. Held, rejected, joined and closed reports never move on answers alone.
    /// </summary>
    public static NextState Next(ReportState report, IReadOnlyCollection<CountedVote> votes, CountedVote latest, DateTimeOffset now)
    {
        if (!IsLive(report.Tier, report.Status, report.ExpiresAt, now))
        {
            return new NextState(report.Status, report.ExpiresAt);
        }

        var counted = votes.Where(v => v.Weight > 0).ToList();
        var stillThere = counted.Where(v => v.Kind == VoteKind.StillThere).ToList();
        var cleared = counted.Where(v => v.Kind == VoteKind.Cleared).ToList();
        return report.Tier == ProblemTier.Permanent
            ? NextPermanent(report, stillThere, cleared)
            : NextTemporary(report, stillThere, cleared, latest, now);
    }

    private static NextState NextPermanent(ReportState report, List<CountedVote> stillThere, List<CountedVote> cleared)
    {
        // Only a repair or a moderator takes a confirmed permanent problem off the map.
        if (report.Status != ReportStatus.Pending)
        {
            return new NextState(report.Status, null);
        }

        if (IsEnoughForPermanent(stillThere))
        {
            return new NextState(ReportStatus.Verified, null, Verified: true);
        }

        return IsEnoughForPermanent(cleared) && Weight(cleared) > Weight(stillThere)
            ? new NextState(ReportStatus.Cleared, null, Closed: true)
            : new NextState(report.Status, null);
    }

    private static NextState NextTemporary(
        ReportState report, List<CountedVote> stillThere, List<CountedVote> cleared, CountedVote latest, DateTimeOffset now)
    {
        if (latest.Kind == VoteKind.StillThere)
        {
            var confirmed = report.Status == ReportStatus.Unconfirmed && Weight(stillThere) >= ConfirmNeeded;
            return new NextState(confirmed ? ReportStatus.Open : report.Status, ExtendedExpiry(report, latest.At));
        }

        // An old "still there" must not outvote a fresh "gone", so only those from the last lifespan count here.
        var fresh = stillThere.Where(v => now - v.At <= report.Lifespan).ToList();
        var needed = report.TrustedOrigin || report.Status == ReportStatus.Verified ? ClearNeededWhenTrusted : ClearNeeded;
        return Weight(cleared) >= needed && Weight(cleared) > Weight(fresh)
            ? new NextState(ReportStatus.Cleared, report.ExpiresAt, Closed: true)
            : new NextState(report.Status, report.ExpiresAt);
    }

    private static bool IsEnoughForPermanent(List<CountedVote> votes) =>
        Weight(votes) >= PermanentWeightNeeded && votes.Count >= PermanentPeopleNeeded;

    private static double Weight(IEnumerable<CountedVote> votes) => votes.Sum(v => v.Weight);

    /// <summary>How the reporter's trust changes. It grows only when other people or a moderator confirm a report.</summary>
    public static int TrustChange(ReportStatus from, ReportStatus to, bool byModerator)
    {
        if (from == to)
        {
            return 0;
        }

        return to switch
        {
            ReportStatus.Rejected => byModerator ? -5 : 0,
            ReportStatus.Verified => byModerator ? 3 : 2,
            ReportStatus.Open when from == ReportStatus.Unconfirmed => 1,
            _ => 0
        };
    }

    /// <summary>What everyone may read, or null for a report only its reporter and moderators may see.</summary>
    public static PublicReportState? PublicState(ProblemTier tier, ReportStatus status, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (status is ReportStatus.Held or ReportStatus.Rejected)
        {
            return null;
        }

        if (!IsLive(tier, status, expiresAt, now))
        {
            return PublicReportState.Ended;
        }

        return (tier, status) switch
        {
            (ProblemTier.Permanent, ReportStatus.Pending) => PublicReportState.Checking,
            (ProblemTier.Temporary, ReportStatus.Unconfirmed) => PublicReportState.Reported,
            _ => PublicReportState.Confirmed
        };
    }

    public static double ToPublicPlace(double degrees) => SnapTo(degrees, PublicGridDegrees);

    public static Point ToPublicPoint(Point spot) => GeoShapes.Point(ToPublicPlace(spot.X), ToPublicPlace(spot.Y));

    public static double SnapTo(double degrees, double grid) => Math.Round(Math.Round(degrees / grid) * grid, 5);

    /// <summary>Distance over the ground in meters.</summary>
    public static double DistanceMeters(double latitudeA, double longitudeA, double latitudeB, double longitudeB)
    {
        const double earthRadius = 6_371_008.8;
        var halfLatitude = double.DegreesToRadians(latitudeB - latitudeA) / 2;
        var halfLongitude = double.DegreesToRadians(longitudeB - longitudeA) / 2;
        var h = Math.Pow(Math.Sin(halfLatitude), 2)
            + Math.Cos(double.DegreesToRadians(latitudeA)) * Math.Cos(double.DegreesToRadians(latitudeB)) * Math.Pow(Math.Sin(halfLongitude), 2);
        return 2 * earthRadius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
