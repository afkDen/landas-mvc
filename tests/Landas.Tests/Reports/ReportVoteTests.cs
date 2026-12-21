using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Reports;

[TestFixture]
public class ReportVoteTests : ReportDatabaseTest
{
    /// <param name="metersAway">How far north of the report the person stands.</param>
    private Task<ServiceResult<VoteEligibility>> CastAsync(ApplicationUser voter, Report report, VoteKind answer, double metersAway = 0) =>
        Get<IReportVoteService>().CastAsync(voter.Id, report.Id, answer, report.Location.Y + metersAway * Meter, report.Location.X);

    private Task<Report> LoadAsync(Report report) =>
        Reload().Reports.Include(r => r.Votes).Include(r => r.Reporter).SingleAsync(r => r.Id == report.Id);

    [Test]
    public async Task Vote_still_there_keeps_the_report_longer()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);
        var before = report.ExpiresAt;

        // Act
        var result = await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);

        // Assert
        Assert.That(result.Value, Is.EqualTo(VoteEligibility.Counted));
        Assert.That((await LoadAsync(report)).ExpiresAt, Is.GreaterThan(before!.Value));
    }

    [Test]
    public async Task Vote_on_an_unconfirmed_report_confirms_it_and_raises_the_reporters_trust()
    {
        // Arrange
        var reporter = await AddWalkerAsync(trust: 0);
        var report = await AddReportAsync(reporter.Id, ReportStatus.Unconfirmed);

        // Act
        await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);

        // Assert
        var stored = await LoadAsync(report);
        Assert.That((stored.Status, stored.Reporter!.Trust, stored.HasUnseenUpdate), Is.EqualTo((ReportStatus.Open, 1, true)));
    }

    [Test]
    public async Task Vote_on_own_report_is_refused()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var report = await AddReportAsync(reporter.Id);

        // Act
        var result = await CastAsync(reporter, report, VoteKind.Cleared);

        // Assert
        Assert.That(result.Value, Is.EqualTo(VoteEligibility.OwnReport));
        Assert.That((await LoadAsync(report)).Votes, Is.Empty);
    }

    [Test]
    public async Task Vote_from_far_away_leaves_no_trace()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);

        // Act
        var result = await CastAsync(await AddWalkerAsync(), report, VoteKind.Cleared, metersAway: 70);

        // Assert
        Assert.That(result.Value, Is.EqualTo(VoteEligibility.TooFar));
        Assert.That((await LoadAsync(report)).Votes, Is.Empty);
    }

    [Test]
    public async Task Vote_by_an_account_made_today_is_not_counted()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);

        // Act
        var result = await CastAsync(await AddWalkerAsync(accountDays: 0.5), report, VoteKind.Cleared);

        // Assert
        Assert.That(result.Value, Is.EqualTo(VoteEligibility.NoSay));
        Assert.That((await LoadAsync(report)).Status, Is.EqualTo(ReportStatus.Open));
    }

    [Test]
    public async Task Vote_gone_closes_the_report_and_the_next_answer_comes_too_late()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);

        // Act
        await CastAsync(await AddWalkerAsync(), report, VoteKind.Cleared);
        var late = await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);

        // Assert
        var stored = await LoadAsync(report);
        Assert.That(stored.Status, Is.EqualTo(ReportStatus.Cleared));
        Assert.That(stored.ClosedAt, Is.Not.Null);
        Assert.That(late.Value, Is.EqualTo(VoteEligibility.Closed));
    }

    [Test]
    public async Task Vote_again_by_the_same_person_replaces_the_earlier_answer()
    {
        // Arrange: a permanent problem needs two people, so one person answering twice must not be enough.
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Pending, "no_curb_ramp");
        var voter = await AddWalkerAsync(trust: 60);

        await CastAsync(voter, report, VoteKind.StillThere);
        await CastAsync(voter, report, VoteKind.StillThere);

        var stored = await LoadAsync(report);
        Assert.That((stored.Votes.Count, stored.Status), Is.EqualTo((1, ReportStatus.Pending)));
    }

    [Test]
    public async Task Vote_by_two_people_confirms_a_permanent_problem()
    {
        // Arrange
        var reporter = await AddWalkerAsync(trust: 0);
        var report = await AddReportAsync(reporter.Id, ReportStatus.Pending, "no_curb_ramp");

        // Act
        await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);
        await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);

        // Assert
        var stored = await LoadAsync(report);
        Assert.That((stored.Status, stored.Reporter!.Trust), Is.EqualTo((ReportStatus.Verified, 2)));
        Assert.That(stored.VerifiedAt, Is.Not.Null);
    }

    [Test]
    public async Task Vote_at_the_same_moment_counts_both_answers()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Pending, "no_curb_ramp");
        var voters = new[] { await AddWalkerAsync(), await AddWalkerAsync() };

        // Act: each answer has its own database session, like two requests.
        await Task.WhenAll(voters.Select(async voter =>
        {
            await using var scope = App.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IReportVoteService>()
                .CastAsync(voter.Id, report.Id, VoteKind.StillThere, report.Location.Y, report.Location.X);
        }));

        // Assert
        var stored = await LoadAsync(report);
        Assert.That((stored.Votes.Count, stored.Status), Is.EqualTo((2, ReportStatus.Verified)));
    }

    [Test]
    public async Task Vote_after_a_repair_needs_new_answers_and_gone_finishes_the_repair()
    {
        // Arrange: two people confirmed it, then the city said the work was done.
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Pending, "no_curb_ramp");
        await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);
        await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);
        App.Clock.Advance(TimeSpan.FromMinutes(1));
        var stored = await LoadAsync(report);
        stored.Status = ReportStatus.Pending;
        Db.Repairs.Add(new Repair
        {
            ReportId = report.Id, AreaCode = Manila, Status = RepairStatus.Done, CreatedAt = App.Clock.GetUtcNow(), UpdatedAt = App.Clock.GetUtcNow()
        });
        await Db.SaveChangesAsync();
        App.Clock.Advance(TimeSpan.FromMinutes(1));

        // Act
        await CastAsync(await AddWalkerAsync(), report, VoteKind.Cleared);
        await CastAsync(await AddWalkerAsync(), report, VoteKind.Cleared);

        // Assert
        Assert.That((await LoadAsync(report)).Status, Is.EqualTo(ReportStatus.Cleared));
        Assert.That((await Db.Repairs.SingleAsync(r => r.ReportId == report.Id)).Status, Is.EqualTo(RepairStatus.Resolved));
    }

    [Test]
    public async Task Vote_on_a_held_report_says_there_is_no_such_report()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Held);

        // Act
        var result = await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task Trust_from_other_people_stops_at_five_a_day()
    {
        // Arrange
        var reporter = await AddWalkerAsync(trust: 0);
        for (var i = 0; i < 7; i++)
        {
            var report = await AddReportAsync(reporter.Id, ReportStatus.Unconfirmed);
            await CastAsync(await AddWalkerAsync(), report, VoteKind.StillThere);
        }

        // Act and assert
        Assert.That((await Reload().Users.FindAsync(reporter.Id))!.Trust, Is.EqualTo(5));
    }
}
