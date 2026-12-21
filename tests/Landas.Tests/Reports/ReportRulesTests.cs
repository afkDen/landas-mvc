using Landas.Web.Models.Entities;
using Landas.Web.Services.Reports;

namespace Landas.Tests.Reports;

/// <summary>Every threshold in the life of a report, without a database.</summary>
[TestFixture]
public class ReportRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan SixHours = TimeSpan.FromHours(6);
    private static readonly Guid Reporter = Guid.NewGuid();
    private static readonly Guid Voter = Guid.NewGuid();

    private static ReportState Temporary(ReportStatus status = ReportStatus.Open, bool trusted = false, double seenHoursAgo = 1, double hoursLeft = 5) =>
        new(ProblemTier.Temporary, status, Now.AddHours(-seenHoursAgo), Now.AddHours(hoursLeft), trusted, SixHours);

    private static ReportState Permanent(ReportStatus status = ReportStatus.Pending) =>
        new(ProblemTier.Permanent, status, Now.AddDays(-1), null, false, null);

    private static CountedVote StillThere(double weight = 1, double hoursAgo = 0) => new(VoteKind.StillThere, weight, Now.AddHours(-hoursAgo));

    private static CountedVote Gone(double weight = 1) => new(VoteKind.Cleared, weight, Now);

    /// <summary>The last vote is the new one.</summary>
    private static NextState Next(ReportState report, params CountedVote[] votes) => ReportRules.Next(report, votes, votes[^1], Now);

    // ---------- who has a say ----------

    [TestCase(-1, 30, 0)]
    [TestCase(0, 30, 0.5)]
    [TestCase(4, 30, 0.5)]
    [TestCase(5, 30, 1)]
    [TestCase(49, 30, 1)]
    [TestCase(50, 30, 1.5)]
    [TestCase(100, 0.99, 0)]
    [TestCase(100, 1, 1.5)]
    public void VoteWeight_FollowsTrustAndAccountAge(int trust, double accountDays, double expected)
    {
        var weight = ReportRules.VoteWeight(trust, Now.AddDays(-accountDays), Now);

        Assert.That(weight, Is.EqualTo(expected));
    }

    [TestCase(49, VoteEligibility.Counted)]
    [TestCase(66, VoteEligibility.Counted)]
    [TestCase(66.1, VoteEligibility.TooFar)]
    [TestCase(double.NaN, VoteEligibility.TooFar)]
    public void Eligibility_NeedsSomeoneCloseToTheSpot(double metersAway, VoteEligibility expected)
    {
        var eligibility = ReportRules.Eligibility(Temporary(), Reporter, Voter, metersAway, weight: 1, Now);

        Assert.That(eligibility, Is.EqualTo(expected));
    }

    [Test]
    public void SomeoneWithin50MetersOfTheRealSpot_IsAlwaysCloseEnoughToThePublicOne()
    {
        // Arrange: spots spread over one square of the public grid, each with a person 50 m away in every direction.
        var tooFar = new List<double>();
        for (var step = 0; step <= 10; step++)
        {
            var (latitude, longitude) = (14.5 + step * 0.00002, 121.0 + step * 0.00002);
            var place = (Latitude: ReportRules.ToPublicPlace(latitude), Longitude: ReportRules.ToPublicPlace(longitude));

            // Act
            for (var angle = 0; angle < 360; angle += 15)
            {
                var north = 50 * Math.Cos(angle * Math.PI / 180) / 111_195;
                var east = 50 * Math.Sin(angle * Math.PI / 180) / (111_195 * Math.Cos(latitude * Math.PI / 180));
                var meters = ReportRules.DistanceMeters(place.Latitude, place.Longitude, latitude + north, longitude + east);
                if (meters > ReportRules.ProximityMeters)
                {
                    tooFar.Add(meters);
                }
            }
        }

        // Assert
        Assert.That(tooFar, Is.Empty);
    }

    [Test]
    public void Eligibility_OfTheReporter_IsAlwaysRefused()
    {
        var eligibility = ReportRules.Eligibility(Temporary(), Reporter, Reporter, metersAway: 0, weight: 1.5, Now);

        Assert.That(eligibility, Is.EqualTo(VoteEligibility.OwnReport));
    }

    [Test]
    public void Eligibility_WhenTheReporterDeletedTheirAccount_StillCountsOthers()
    {
        var eligibility = ReportRules.Eligibility(Temporary(), reporterId: null, Voter, metersAway: 0, weight: 1, Now);

        Assert.That(eligibility, Is.EqualTo(VoteEligibility.Counted));
    }

    [TestCase(ReportStatus.Cleared)]
    [TestCase(ReportStatus.Held)]
    [TestCase(ReportStatus.Rejected)]
    [TestCase(ReportStatus.Merged)]
    public void Eligibility_OnAReportThatIsNotLive_IsRefused(ReportStatus status)
    {
        var eligibility = ReportRules.Eligibility(Temporary(status), Reporter, Voter, metersAway: 0, weight: 1, Now);

        Assert.That(eligibility, Is.EqualTo(VoteEligibility.Closed));
    }

    [Test]
    public void Eligibility_WithoutWeight_HasNoSay()
    {
        var eligibility = ReportRules.Eligibility(Temporary(), Reporter, Voter, metersAway: 0, weight: 0, Now);

        Assert.That(eligibility, Is.EqualTo(VoteEligibility.NoSay));
    }

    // ---------- temporary problems ----------

    [Test]
    public void TemporaryReport_IsNoLongerLive_AtTheMomentItExpires()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ReportRules.IsLive(ProblemTier.Temporary, ReportStatus.Open, Now.AddTicks(1), Now), Is.True);
            Assert.That(ReportRules.IsLive(ProblemTier.Temporary, ReportStatus.Open, Now, Now), Is.False);
        });
    }

    [Test]
    public void StillThere_AddsOneLifespanFromTheAnswer()
    {
        var next = Next(Temporary(hoursLeft: 1), StillThere());

        Assert.That(next.ExpiresAt, Is.EqualTo(Now + SixHours));
    }

    [Test]
    public void StillThere_NeverShortensALaterExpiry()
    {
        var next = Next(Temporary(hoursLeft: 20), StillThere());

        Assert.That(next.ExpiresAt, Is.EqualTo(Now.AddHours(20)));
    }

    [Test]
    public void StillThere_StopsAtTenLifespans()
    {
        var report = Temporary(seenHoursAgo: 58, hoursLeft: 1);

        var next = Next(report, StillThere());

        Assert.That(next.ExpiresAt, Is.EqualTo(report.CreatedAt.AddHours(60)));
    }

    [Test]
    public void ReportFromANewAccount_IsConfirmedAtWeightOne()
    {
        var report = Temporary(ReportStatus.Unconfirmed);

        Assert.Multiple(() =>
        {
            Assert.That(Next(report, StillThere(0.5)).Status, Is.EqualTo(ReportStatus.Unconfirmed));
            Assert.That(Next(report, StillThere(0.5), StillThere(0.5)).Status, Is.EqualTo(ReportStatus.Open));
        });
    }

    [Test]
    public void Gone_ClosesAnOrdinaryReport_AtWeightOne()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Next(Temporary(), Gone(0.5)).Closed, Is.False);
            Assert.That(Next(Temporary(), Gone(1)), Is.EqualTo(new NextState(ReportStatus.Cleared, Now.AddHours(5), Closed: true)));
        });
    }

    [Test]
    public void Gone_NeedsWeightTwo_WhenATrustedPersonReportedIt()
    {
        var report = Temporary(trusted: true);

        Assert.Multiple(() =>
        {
            Assert.That(Next(report, Gone(1.5)).Closed, Is.False);
            Assert.That(Next(report, Gone(1), Gone(1)).Closed, Is.True);
        });
    }

    [Test]
    public void Gone_LosesToAFreshStillThere_ButNotToAnOldOne()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Next(Temporary(), StillThere(1.5), Gone(1)).Closed, Is.False);
            Assert.That(Next(Temporary(), StillThere(1.5, hoursAgo: 7), Gone(1)).Closed, Is.True);
        });
    }

    [Test]
    public void Answers_NeverBringBackAnExpiredReport()
    {
        var expired = Temporary(hoursLeft: -1);

        var next = Next(expired, StillThere(1.5));

        Assert.That(next, Is.EqualTo(new NextState(ReportStatus.Open, expired.ExpiresAt)));
    }

    // ---------- permanent problems ----------

    [Test]
    public void PermanentProblem_NeedsWeightTwoFromTwoPeople()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Next(Permanent(), StillThere(2)).Status, Is.EqualTo(ReportStatus.Pending), "one person");
            Assert.That(Next(Permanent(), StillThere(1), StillThere(0.5)).Status, Is.EqualTo(ReportStatus.Pending), "weight 1.5");
            Assert.That(Next(Permanent(), StillThere(1), StillThere(1)), Is.EqualTo(new NextState(ReportStatus.Verified, null, Verified: true)));
        });
    }

    [Test]
    public void PermanentProblem_IsClosedByTwoPeople_OnlyBeforeItIsConfirmed()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Next(Permanent(), Gone(), Gone()).Status, Is.EqualTo(ReportStatus.Cleared));
            Assert.That(Next(Permanent(ReportStatus.Verified), Gone(), Gone()).Status, Is.EqualTo(ReportStatus.Verified));
        });
    }

    [Test]
    public void AnswersWithoutWeight_AreNotCountedAsPeople()
    {
        var next = Next(Permanent(), StillThere(1.5), StillThere(0), StillThere(0.5));

        Assert.That(next.Status, Is.EqualTo(ReportStatus.Verified));
        Assert.That(Next(Permanent(), StillThere(0), StillThere(2)).Status, Is.EqualTo(ReportStatus.Pending));
    }

    // ---------- first status, trust, flags, what everyone may read ----------

    [TestCase(ProblemTier.Temporary, true, false, ReportStatus.Open)]
    [TestCase(ProblemTier.Temporary, false, false, ReportStatus.Unconfirmed)]
    [TestCase(ProblemTier.Temporary, false, true, ReportStatus.Held)]
    [TestCase(ProblemTier.Temporary, true, true, ReportStatus.Open)]
    [TestCase(ProblemTier.Permanent, true, false, ReportStatus.Pending)]
    [TestCase(ProblemTier.Permanent, false, false, ReportStatus.Pending)]
    [TestCase(ProblemTier.Permanent, false, true, ReportStatus.Held)]
    public void FirstStatus_DependsOnTheKindTheReporterAndTheArea(ProblemTier tier, bool trusted, bool busy, ReportStatus expected) =>
        Assert.That(ReportRules.FirstStatus(tier, trusted, busy), Is.EqualTo(expected));

    [TestCase(ReportStatus.Unconfirmed, ReportStatus.Open, false, 1)]
    [TestCase(ReportStatus.Pending, ReportStatus.Verified, false, 2)]
    [TestCase(ReportStatus.Pending, ReportStatus.Verified, true, 3)]
    [TestCase(ReportStatus.Open, ReportStatus.Rejected, true, -5)]
    [TestCase(ReportStatus.Open, ReportStatus.Cleared, false, 0)]
    [TestCase(ReportStatus.Held, ReportStatus.Open, true, 0)]
    [TestCase(ReportStatus.Verified, ReportStatus.Verified, false, 0)]
    public void Trust_MovesOnlyWhenOthersDecide(ReportStatus from, ReportStatus to, bool byModerator, int expected) =>
        Assert.That(ReportRules.TrustChange(from, to, byModerator), Is.EqualTo(expected));

    [TestCase(0, 30, 1)]
    [TestCase(0, 0.5, 0.5)]
    [TestCase(-1, 30, 0.5)]
    public void FlagWeight_IsLowerForNewAndDistrustedAccounts(int trust, double accountDays, double expected) =>
        Assert.That(ReportRules.FlagWeight(trust, Now.AddDays(-accountDays), Now), Is.EqualTo(expected));

    [TestCase(ProblemTier.Temporary, ReportStatus.Unconfirmed, 1, PublicReportState.Reported)]
    [TestCase(ProblemTier.Temporary, ReportStatus.Open, 1, PublicReportState.Confirmed)]
    [TestCase(ProblemTier.Temporary, ReportStatus.Open, -1, PublicReportState.Ended)]
    [TestCase(ProblemTier.Temporary, ReportStatus.Cleared, 1, PublicReportState.Ended)]
    [TestCase(ProblemTier.Permanent, ReportStatus.Pending, 0, PublicReportState.Checking)]
    [TestCase(ProblemTier.Permanent, ReportStatus.Verified, 0, PublicReportState.Confirmed)]
    [TestCase(ProblemTier.Temporary, ReportStatus.Held, 1, null)]
    [TestCase(ProblemTier.Permanent, ReportStatus.Rejected, 0, null)]
    public void PublicState_NeverShowsHeldOrRejectedReports(ProblemTier tier, ReportStatus status, int hoursLeft, PublicReportState? expected) =>
        Assert.That(ReportRules.PublicState(tier, status, tier == ProblemTier.Permanent ? null : Now.AddHours(hoursLeft), Now), Is.EqualTo(expected));

    [Test]
    public void Distance_IsMeasuredOverTheGround()
    {
        var meters = ReportRules.DistanceMeters(14.5995, 120.9842, 14.5995 + 100 / 111_195.0, 120.9842);

        Assert.That(meters, Is.EqualTo(100).Within(0.5));
    }

    [Test]
    public void PublicPlace_IsRoundedToAGrid()
    {
        Assert.That(ReportRules.ToPublicPlace(14.599512), Is.EqualTo(14.5996));
        Assert.That(ReportRules.ToPublicPlace(14.599588), Is.EqualTo(14.5996));
    }
}
