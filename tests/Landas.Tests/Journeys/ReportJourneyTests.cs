using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>Reports from sending to deleting, and the walk of one barrier from a walker's report to a closed one.</summary>
[TestFixture]
public class ReportJourneyTests : JourneyTest
{
    [Test]
    public async Task A_report_is_created_read_edited_and_deleted_only_by_the_person_who_sent_it()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var other = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);
        var stranger = await App.CreateBrowserForAsync(other);
        var spot = NewSpot();

        // Act: send bad forms.
        using var noKind = await browser.PostFormAsync("/reports/create", "/reports/create", ReportFields("", spot));
        using var unknownKind = await browser.PostFormAsync("/reports/create", "/reports/create", ReportFields("no_such_kind", spot));
        using var elsewhere = await browser.PostFormAsync("/reports/create", "/reports/create",
            ReportFields("blocked_sidewalk", (51.5, -0.12)));
        using var longNote = await browser.PostFormAsync("/reports/create", "/reports/create",
            ReportFields("blocked_sidewalk", spot, new string('x', 501)));

        // Assert
        foreach (var bad in new[] { noKind, unknownKind, elsewhere, longNote })
        {
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the form comes back with a message");
        }

        Assert.That(await Db.Reports.AnyAsync(r => r.ReporterId == walker.Id), Is.False);

        // Act: send a good one, twice with the same key.
        var key = Guid.NewGuid();
        using var created = await browser.PostFormAsync("/reports/create", "/reports/create",
            ReportFields("blocked_sidewalk", spot, "  a cart blocks the way  ", key));
        using var again = await browser.PostFormAsync("/reports/create", "/reports/create",
            ReportFields("blocked_sidewalk", spot, "a cart blocks the way", key));

        // Assert
        var report = await Db.Reports.SingleAsync(r => r.ReporterId == walker.Id);
        Assert.That(created.Headers.Location!.ToString(), Is.EqualTo($"/reports/details/{report.Id}"));
        Assert.That(again.Headers.Location!.ToString(), Is.EqualTo(created.Headers.Location.ToString()), "sending twice made one report");
        Assert.That((report.Status, report.Tier, report.Note, report.AreaCode),
            Is.EqualTo((ReportStatus.Open, ProblemTier.Temporary, "a cart blocks the way", Manila)));

        // Act: read it.
        var own = await browser.GetStringAsync($"/reports/details/{report.Id}");
        var mine = await browser.GetStringAsync("/reports/mine");
        var seenByOther = await stranger.GetStringAsync($"/reports/details/{report.Id}");

        // Assert
        Assert.That(own, Does.Contain("a cart blocks the way"));
        Assert.That(mine, Does.Contain(report.Id.ToString()));
        Assert.That(seenByOther, Does.Not.Contain("a cart blocks the way"), "the note is for the reporter only");

        // Act: another person tries to edit and delete it.
        var fields = ReportFields("blocked_sidewalk", spot, "taken over").Append(("RowVersion", Convert.ToBase64String(report.RowVersion))).ToArray();
        using var editPage = await stranger.GetAsync($"/reports/edit/{report.Id}");
        using var editPost = await stranger.PostFormAsync($"/reports/details/{report.Id}", $"/reports/edit/{report.Id}", fields);
        using var deletePage = await stranger.GetAsync($"/reports/delete/{report.Id}");
        using var deletePost = await stranger.PostFormAsync($"/reports/details/{report.Id}", $"/reports/delete/{report.Id}",
            ("RowVersion", Convert.ToBase64String(report.RowVersion)));

        // Assert
        Assert.That(new[] { editPage, editPost, deletePage, deletePost }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Reload().Reports.SingleAsync(r => r.Id == report.Id)).Note, Is.EqualTo("a cart blocks the way"));

        // Act: the reporter edits it, then an edit made from the old page is refused.
        using var editForm = await browser.GetAsync($"/reports/edit/{report.Id}");
        using var edited = await browser.PostFormAsync($"/reports/edit/{report.Id}", $"/reports/edit/{report.Id}", fields.Select(f => f.Item1 == "Note" ? ("Note", "the cart is gone, a bin is there") : f).ToArray());
        var afterEdit = await FollowAsync(browser, edited);
        using var stale = await browser.PostFormAsync($"/reports/edit/{report.Id}", $"/reports/edit/{report.Id}", fields);

        // Assert
        Assert.That(editForm.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(afterEdit, Does.Contain("the cart is gone, a bin is there"));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Reports.SingleAsync(r => r.Id == report.Id)).Note, Is.EqualTo("the cart is gone, a bin is there"),
            "the stale form did not overwrite the newer words");

        // Act: another report gets an answer from a neighbor, so it can no longer be changed.
        var second = await App.CreateBrowserForAsync(walker);
        var otherSpot = NewSpot();
        using var createdSecond = await second.PostFormAsync("/reports/create", "/reports/create", ReportFields("blocked_sidewalk", otherSpot, "second"));
        var secondReport = await Db.Reports.SingleAsync(r => r.ReporterId == walker.Id && r.Note == "second");
        await VoteAsync(stranger, secondReport.Id, "yes", otherSpot.Latitude, otherSpot.Longitude);
        using var lockedEdit = await second.PostFormAsync("/reports/create", $"/reports/edit/{secondReport.Id}",
            [.. ReportFields("blocked_sidewalk", otherSpot, "late change"), ("RowVersion", Convert.ToBase64String(secondReport.RowVersion))]);
        using var lockedDelete = await second.PostFormAsync("/reports/create", $"/reports/delete/{secondReport.Id}",
            ("RowVersion", Convert.ToBase64String(secondReport.RowVersion)));

        // Assert
        var kept = await Reload().Reports.SingleAsync(r => r.Id == secondReport.Id);
        Assert.That(kept.Note, Is.EqualTo("second"));
        Assert.That(lockedDelete.Headers.Location!.ToString(), Is.EqualTo($"/reports/details/{secondReport.Id}"), "it stays and says why");

        // Act: the reporter deletes the first one.
        using var askDelete = await browser.GetAsync($"/reports/delete/{report.Id}");
        var current = await Reload().Reports.SingleAsync(r => r.Id == report.Id);
        using var deleted = await browser.PostFormAsync($"/reports/delete/{report.Id}", $"/reports/delete/{report.Id}",
            ("RowVersion", Convert.ToBase64String(current.RowVersion)));

        // Assert
        Assert.That(askDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/reports/mine"));
        Assert.That(await Reload().Reports.AnyAsync(r => r.Id == report.Id), Is.False);
        Assert.That((await browser.GetAsync($"/reports/details/{report.Id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_reported_barrier_is_confirmed_repaired_and_closed()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var (first, second, third) = (await AddWalkerAsync(), await AddWalkerAsync(), await AddWalkerAsync(accountDays: 0.2));
        var officer = await AddStaffAsync(StaffRole.Officer, Manila);
        var elsewhere = await AddStaffAsync(StaffRole.Officer, Makati);
        var (spotLat, spotLon) = (ManilaLatitude + 0.05, ManilaLongitude);
        using var reporting = await App.CreateBrowserForAsync(reporter);
        using var browserOne = await App.CreateBrowserForAsync(first);
        using var browserTwo = await App.CreateBrowserForAsync(second);
        using var newcomer = await App.CreateBrowserForAsync(third);
        using var city = await App.CreateBrowserForAsync(officer);
        using var otherCity = await App.CreateBrowserForAsync(elsewhere);
        var place = $"place={Manila}";

        // Act: a walker reports a missing curb ramp.
        using var sent = await reporting.PostFormAsync("/reports/create", "/reports/create",
            ReportFields("no_curb_ramp", (ManilaLatitude, ManilaLongitude), "no ramp at the crossing"));
        var report = await Db.Reports.SingleAsync(r => r.ReporterId == reporter.Id);
        var detailsPage = $"/reports/details/{report.Id}";

        // Assert
        Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((report.Status, report.Tier, report.AreaCode), Is.EqualTo((ReportStatus.Pending, ProblemTier.Permanent, Manila)));

        // Act: the city office cannot plan a repair for a barrier nobody has confirmed.
        using var tooEarly = await city.PostFormAsync($"/console/evidence?place={Manila}", $"/console/repairs/create/{report.Id}", ("Note", "too early"));

        // Assert
        Assert.That(tooEarly.Headers.Location!.ToString(), Is.EqualTo($"/console/barriers/{report.Id}"));
        Assert.That(await Db.Repairs.AnyAsync(r => r.ReportId == report.Id), Is.False);

        // Act: answers that must not count, then two that do.
        var ownAnswer = await VoteAsync(reporting, report.Id, "yes", ManilaLatitude, ManilaLongitude);
        var tooFar = await VoteAsync(browserOne, report.Id, "yes", ManilaLatitude + 0.001, ManilaLongitude);
        var tooNew = await VoteAsync(newcomer, report.Id, "yes", ManilaLatitude, ManilaLongitude);
        var firstYes = await VoteAsync(browserOne, report.Id, "yes", ManilaLatitude, ManilaLongitude);
        var afterOne = (await Reload().Reports.SingleAsync(r => r.Id == report.Id)).Status;
        var secondYes = await VoteAsync(browserTwo, report.Id, "yes", ManilaLatitude, ManilaLongitude);

        // Assert
        Assert.That(new[] { ownAnswer, tooFar, tooNew }, Has.All.EqualTo("""{"received":true,"counted":false}"""));
        Assert.That(new[] { firstYes, secondYes }, Has.All.EqualTo("""{"received":true,"counted":true}"""));
        Assert.That(afterOne, Is.EqualTo(ReportStatus.Pending), "one person is not enough for a lasting barrier");
        var confirmed = await Reload().Reports.Include(r => r.Reporter).SingleAsync(r => r.Id == report.Id);
        Assert.That(confirmed.Status, Is.EqualTo(ReportStatus.Verified));
        Assert.That(confirmed.Reporter!.Trust, Is.EqualTo(12), "the reporter earns trust when others confirm");

        // Act: the officer plans the repair; the officer of another area cannot see or change any of it.
        var create = $"/console/repairs/create/{report.Id}";
        using var planned = await city.PostFormAsync(create, create,
            ("PlannedFor", PhilippineToday().AddDays(7).ToString("yyyy-MM-dd")), ("Note", "Order 41"));
        var barrierPage = await FollowAsync(city, planned);
        var repair = await Db.Repairs.Include(r => r.Updates).SingleAsync(r => r.ReportId == report.Id);
        using var theirList = await otherCity.GetAsync($"/console/barriers?place={Makati}");
        using var theirPage = await otherCity.GetAsync($"/console/barriers/{report.Id}");
        using var theirEdit = await otherCity.PostFormAsync($"/console/evidence?place={Makati}", $"/console/repairs/{repair.Id}/edit",
            ("ReportId", report.Id.ToString()), ("RowVersion", Convert.ToBase64String(repair.RowVersion)), ("Note", "mine now"));
        using var theirCsv = await otherCity.PostFormAsync($"/console/evidence?place={Makati}", "/console/evidence/csv", ("place", Makati));

        // Assert
        Assert.That(barrierPage, Does.Contain("Plan saved.").And.Contain("Order 41"));
        Assert.That((repair.Status, repair.AreaCode, repair.OfficerId), Is.EqualTo((RepairStatus.Scheduled, Manila, officer.Id)));
        Assert.That(await city.GetStringAsync($"/console/barriers?{place}"), Does.Contain(report.Id.ToString()));
        Assert.That(await theirList.Content.ReadAsStringAsync(), Does.Not.Contain(report.Id.ToString()));
        Assert.That(theirPage.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(theirEdit.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await theirCsv.Content.ReadAsStringAsync(), Does.Not.Contain("Order 41"));
        Assert.That((await Reload().Repairs.SingleAsync(r => r.Id == repair.Id)).Note, Is.EqualTo("Order 41"));

        // Act: the officer says the work is done. Walkers are asked again, and old answers no longer count.
        App.Clock.Advance(TimeSpan.FromMinutes(5));
        var done = $"/console/repairs/{repair.Id}/done";
        using var finished = await city.PostFormAsync(done, done,
            ("reportId", report.Id.ToString()), ("rowVersion", await HiddenAsync(city, done, "RowVersion")));
        var afterDone = await FollowAsync(city, finished);

        // Assert
        Assert.That(afterDone, Does.Contain("Walkers near it will be asked"));
        var checking = await Reload().Reports.Include(r => r.Repair).SingleAsync(r => r.Id == report.Id);
        Assert.That((checking.Status, checking.Repair!.Status), Is.EqualTo((ReportStatus.Pending, RepairStatus.Done)));
        Assert.That(checking.HasUnseenUpdate, Is.True, "the reporter is told");
        using var cannotPlanAgain = await city.PostFormAsync($"/console/evidence?place={Manila}", create, ("Note", "again"));
        Assert.That(await Db.Repairs.CountAsync(r => r.ReportId == report.Id), Is.EqualTo(1));

        // Act: walkers near it say it is gone.
        App.Clock.Advance(TimeSpan.FromMinutes(5));
        await VoteAsync(browserOne, report.Id, "no", ManilaLatitude, ManilaLongitude);
        var stillOpen = (await Reload().Reports.SingleAsync(r => r.Id == report.Id)).Status;
        await VoteAsync(browserTwo, report.Id, "no", ManilaLatitude, ManilaLongitude);

        // Assert
        Assert.That(stillOpen, Is.EqualTo(ReportStatus.Pending), "one answer is not enough to close it");
        var closed = await Reload().Reports.Include(r => r.Repair!.Updates).SingleAsync(r => r.Id == report.Id);
        Assert.That(closed.Status, Is.EqualTo(ReportStatus.Cleared));
        Assert.That(closed.ClosedAt, Is.Not.Null);
        Assert.That(closed.Repair!.Status, Is.EqualTo(RepairStatus.Resolved));
        Assert.That(closed.Repair.Updates.Select(u => u.Status),
            Is.EquivalentTo(new[] { RepairStatus.Scheduled, RepairStatus.Done, RepairStatus.Resolved }));

        // Act: after it closed, more answers and edits change nothing; the city office sees it as fixed.
        var late = await VoteAsync(browserOne, report.Id, "yes", ManilaLatitude, ManilaLongitude);
        var consolePage = await city.GetStringAsync($"/console/barriers/{report.Id}");

        // Assert
        Assert.That(late, Is.EqualTo("""{"received":true,"counted":false}"""));
        Assert.That((await Reload().Reports.SingleAsync(r => r.Id == report.Id)).Status, Is.EqualTo(ReportStatus.Cleared));
        Assert.That(consolePage, Does.Not.Contain("/edit"), "a fixed barrier cannot be edited");
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == officer.Id).Select(a => a.Action).ToListAsync(),
            Is.EquivalentTo(new[] { "repair.plan", "repair.done" }));
    }

    private DateOnly PhilippineToday() => Landas.Web.Services.PhilippineTime.Today(App.Clock);
}
