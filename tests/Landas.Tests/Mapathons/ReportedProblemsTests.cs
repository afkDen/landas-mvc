using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class ReportedProblemsTests : MapathonTest
{
    private async Task<Report> AddReportAsync(ReportStatus status, string kind = "broken_surface", string? note = null)
    {
        var report = new Report
        {
            KindCode = kind, Tier = ProblemTier.Permanent, Status = status, Location = GeoShapes.Point(120.985, 14.572),
            AreaCode = Malate, Note = note, CreatedAt = App.Clock.GetUtcNow(), ReporterId = (await AddUserAsync()).Id
        };
        Db.Reports.Add(report);
        await Db.SaveChangesAsync();
        return report;
    }

    [Test]
    public async Task Only_problems_people_can_still_confirm_are_listed_newest_first()
    {
        // Arrange
        var held = await AddReportAsync(ReportStatus.Held);
        var rejected = await AddReportAsync(ReportStatus.Rejected);
        var cleared = await AddReportAsync(ReportStatus.Cleared);
        var older = await AddReportAsync(ReportStatus.Verified);
        App.Clock.Advance(TimeSpan.FromMinutes(5));
        var newer = await AddReportAsync(ReportStatus.Pending, "no_curb_ramp");

        // Act
        var list = await Get<IReportedProblems>().LatestAsync(50);

        // Assert
        var ids = list.Select(p => p.Id).ToList();
        Assert.That(ids, Does.Contain(newer.Id).And.Contain(older.Id));
        Assert.That(ids, Does.Not.Contain(held.Id).And.Not.Contain(rejected.Id).And.Not.Contain(cleared.Id));
        Assert.That(ids.IndexOf(newer.Id), Is.LessThan(ids.IndexOf(older.Id)));
        Assert.That(list.Single(p => p.Id == newer.Id).AreaName, Is.EqualTo("Test Malate"));
    }

    [Test]
    public async Task A_temporary_problem_that_ran_out_is_not_listed()
    {
        var report = await AddReportAsync(ReportStatus.Open, "flooding");
        report.Tier = ProblemTier.Temporary;
        report.ExpiresAt = App.Clock.GetUtcNow().AddHours(-1);
        await Db.SaveChangesAsync();

        var list = await Get<IReportedProblems>().LatestAsync(50);

        Assert.That(list.Select(p => p.Id), Does.Not.Contain(report.Id));
    }

    [Test]
    public async Task The_list_never_says_who_reported_and_respects_the_count()
    {
        await AddReportAsync(ReportStatus.Verified, note: "private note");
        await AddReportAsync(ReportStatus.Verified);

        var list = await Get<IReportedProblems>().LatestAsync(1);

        Assert.That(list, Has.Count.EqualTo(1));
        Assert.That(typeof(ReportedProblem).GetProperties().Select(p => p.Name), Is.EquivalentTo(new[] { "Id", "KindName", "AreaName", "CreatedAt" }));
    }
}
