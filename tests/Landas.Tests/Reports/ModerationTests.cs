using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Reports;

[TestFixture]
public class ModerationTests : ReportDatabaseTest
{
    private IModerationService Moderation => Get<IModerationService>();
    private IReportPhotoService Photos => Get<IReportPhotoService>();

    private Task<ActivityLog> LastActivityAsync(string target) =>
        Reload().ActivityLogs.Where(a => a.Target == target).OrderByDescending(a => a.Id).FirstAsync();

    // ---------- reports ----------

    [Test]
    public async Task Queue_ShowsHeldReportsFirst_AndOnlyFromTheModeratorsArea()
    {
        var moderator = await AddModeratorAsync(Makati);
        var pending = await AddReportAsync(null, ReportStatus.Pending, "no_curb_ramp", areaCode: Makati);
        var held = await AddReportAsync(null, ReportStatus.Held, areaCode: Makati);
        var elsewhere = await AddReportAsync(null, ReportStatus.Held);
        await AddReportAsync(null, areaCode: Makati);

        var queue = await Moderation.GetReportsAsync(moderator.Id, 1);

        Assert.That(queue.Reports.Select(r => r.Id), Is.EqualTo(new[] { held.Id, pending.Id }));
        Assert.That(queue.Reports.Select(r => r.Id), Does.Not.Contain(elsewhere.Id));
    }

    [Test]
    public async Task Queue_GivesAReporterAnotherNameOnEveryReport()
    {
        var reporter = await AddWalkerAsync(trust: 60);
        await AddReportAsync(reporter.Id, ReportStatus.Held);
        await AddReportAsync(reporter.Id, ReportStatus.Held);

        var queue = await Moderation.GetReportsAsync((await AddModeratorAsync()).Id, 1);

        var names = queue.Reports.Where(r => r.Reporter.Band == Web.Models.ViewModels.TrustBand.Trusted).Select(r => r.Reporter.Code).ToList();
        Assert.That(names, Has.Count.EqualTo(2).And.Unique);
        Assert.That(names, Does.Not.Contain(reporter.UserName));
    }

    [Test]
    public async Task Approve_AHeldReport_PutsItOnTheMapAndWritesItDown()
    {
        var moderator = await AddModeratorAsync();
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Held);

        var result = await Moderation.ApproveReportAsync(moderator.Id, report.Id);

        Assert.That(result.Succeeded, Is.True);
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.Status, Is.EqualTo(ReportStatus.Open));
        var entry = await LastActivityAsync($"report:{report.Id}");
        Assert.That((entry.ActorId, entry.Role, entry.Action), Is.EqualTo(((Guid?)moderator.Id, (StaffRole?)StaffRole.Moderator, "report.approve")));
    }

    [Test]
    public async Task Reject_AReport_LowersTrustAndErasesTheNoteAndThePhoto()
    {
        var moderator = await AddModeratorAsync();
        var reporter = await AddWalkerAsync(trust: 10);
        var report = await AddReportAsync(reporter.Id, ReportStatus.Held);
        var photo = await AddPhotoAsync(report);
        Reload();

        var result = await Moderation.RejectReportAsync(moderator.Id, report.Id);

        Assert.That(result.Succeeded, Is.True);
        var stored = await Reload().Reports.Include(r => r.Reporter).Include(r => r.Photo).SingleAsync(r => r.Id == report.Id);
        Assert.Multiple(() =>
        {
            Assert.That((stored.Status, stored.Note, stored.Reporter!.Trust), Is.EqualTo((ReportStatus.Rejected, (string?)null, 5)));
            Assert.That(stored.Photo!.Content, Has.Length.LessThan(10));
        });
        Assert.That(await Photos.GetAsync(photo.Id, reporter.Id), Is.Null);
    }

    [Test]
    public async Task Decisions_OutsideTheModeratorsArea_FindNothing()
    {
        var moderator = await AddModeratorAsync(Makati);
        var report = await AddReportAsync(null, ReportStatus.Held);
        var other = await AddReportAsync(null, ReportStatus.Held, spot: (report.Location.Y + 30 * Meter, report.Location.X));
        var photo = await AddPhotoAsync(report);

        var errors = new[]
        {
            (await Moderation.ApproveReportAsync(moderator.Id, report.Id)).Error,
            (await Moderation.RejectReportAsync(moderator.Id, report.Id)).Error,
            (await Moderation.ApprovePhotoAsync(moderator.Id, photo.Id)).Error,
            (await Moderation.RejectPhotoAsync(moderator.Id, photo.Id)).Error,
            (await Moderation.MergeAsync(moderator.Id, report.Id, other.Id)).Error
        };

        Assert.That(errors, Is.All.EqualTo(ServiceError.NotFound));
        Assert.That(await Photos.GetAsync(photo.Id, moderator.Id), Is.Null);
    }

    [Test]
    public async Task Decisions_WithoutTheRole_FindNothing()
    {
        var report = await AddReportAsync(null, ReportStatus.Held);

        var result = await Moderation.ApproveReportAsync((await AddWalkerAsync(trust: 100)).Id, report.Id);

        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task Decisions_OnTheirOwnReport_AreRefused()
    {
        var moderator = await AddModeratorAsync();
        var report = await AddReportAsync(moderator.Id, ReportStatus.Held);
        var other = await AddReportAsync(null, spot: (report.Location.Y + 30 * Meter, report.Location.X));
        var photo = await AddPhotoAsync(report);

        var errors = new[]
        {
            (await Moderation.ApproveReportAsync(moderator.Id, report.Id)).Error,
            (await Moderation.RejectReportAsync(moderator.Id, report.Id)).Error,
            (await Moderation.ApprovePhotoAsync(moderator.Id, photo.Id)).Error,
            (await Moderation.MergeAsync(moderator.Id, other.Id, report.Id)).Error
        };

        Assert.That(errors, Is.All.EqualTo(ServiceError.Forbidden));
    }

    [Test]
    public async Task Approve_Twice_SaysSomebodyAlreadyDecided()
    {
        var moderator = await AddModeratorAsync();
        var report = await AddReportAsync(null, ReportStatus.Held);
        await Moderation.ApproveReportAsync(moderator.Id, report.Id);

        var again = await Moderation.ApproveReportAsync((await AddModeratorAsync()).Id, report.Id);

        Assert.That((again.Error, again.MessageKey), Is.EqualTo((ServiceError.Conflict, "console_mod_error_done")));
    }

    // ---------- duplicates ----------

    [Test]
    public async Task Pairs_AreReportsOfOneKindWithin60Meters()
    {
        var moderator = await AddModeratorAsync();
        var first = await AddReportAsync(null, kind: "flooding");
        var (latitude, longitude) = (first.Location.Y, first.Location.X);
        var near = await AddReportAsync(null, kind: "flooding", spot: (latitude + 55 / 111_195.0, longitude));
        await AddReportAsync(null, kind: "flooding", spot: (latitude - 65 / 111_195.0, longitude));
        await AddReportAsync(null, spot: (latitude, longitude));

        var pairs = await Moderation.GetPairsAsync(moderator.Id);

        var pair = pairs.Single(p => p.Kind.Code == "flooding");
        Assert.That(new[] { pair.A.Id, pair.B.Id }, Is.EquivalentTo(new[] { first.Id, near.Id }));
        Assert.That(pair.MetersApart, Is.EqualTo(55).Within(1));
    }

    [Test]
    public async Task Merge_MovesAnswersAndThePhoto_AndTheOldLinkLeadsToTheKeptReport()
    {
        // Arrange
        var moderator = await AddModeratorAsync();
        var (reporter, otherReporter) = (await AddWalkerAsync(), await AddWalkerAsync());
        var keep = await AddReportAsync(reporter.Id, ReportStatus.Unconfirmed);
        var duplicate = await AddReportAsync(otherReporter.Id, spot: (keep.Location.Y + 40 * Meter, keep.Location.X));
        var photo = await AddPhotoAsync(duplicate, PhotoStatus.Approved);
        await Get<IReportVoteService>().CastAsync(
            (await AddWalkerAsync()).Id, duplicate.Id, VoteKind.StillThere, duplicate.Location.Y, duplicate.Location.X);
        Reload();

        // Act
        var result = await Moderation.MergeAsync(moderator.Id, duplicate.Id, keep.Id);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var stored = await Reload().Reports.Include(r => r.Votes).Include(r => r.Photo).SingleAsync(r => r.Id == keep.Id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Votes, Has.Count.EqualTo(2), "the walker's answer, and the other reporter as one more");
            Assert.That(stored.Status, Is.EqualTo(ReportStatus.Open));
            Assert.That((stored.Photo!.Id, stored.Photo.UploadedById), Is.EqualTo((photo.Id, (Guid?)otherReporter.Id)));
        });
        Assert.That((await Get<IReportService>().GetDetailsAsync(duplicate.Id, null))!.MovedToId, Is.EqualTo(keep.Id));
        Assert.That((await LastActivityAsync($"report:{duplicate.Id}")).Action, Is.EqualTo("report.merge"));
    }

    [Test]
    public async Task Merge_WhenBothHaveAPhoto_KeepsTheApprovedOne()
    {
        var moderator = await AddModeratorAsync();
        var keep = await AddReportAsync(null);
        var duplicate = await AddReportAsync(null, spot: (keep.Location.Y + 10 * Meter, keep.Location.X));
        await AddPhotoAsync(keep);
        var approved = await AddPhotoAsync(duplicate, PhotoStatus.Approved);
        Reload();

        var result = await Moderation.MergeAsync(moderator.Id, duplicate.Id, keep.Id);

        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        Assert.That((await Reload().ReportPhotos.SingleAsync(p => p.ReportId == keep.Id)).Id, Is.EqualTo(approved.Id));
    }

    [Test]
    public async Task Merge_OfReportsTooFarApartOrOfAnotherKind_IsRefused()
    {
        var moderator = await AddModeratorAsync();
        var keep = await AddReportAsync(null);
        var far = await AddReportAsync(null, spot: (keep.Location.Y + 70 * Meter, keep.Location.X));
        var otherKind = await AddReportAsync(null, kind: "flooding", spot: (keep.Location.Y, keep.Location.X));

        Assert.That((await Moderation.MergeAsync(moderator.Id, far.Id, keep.Id)).Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That((await Moderation.MergeAsync(moderator.Id, otherKind.Id, keep.Id)).Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That((await Moderation.MergeAsync(moderator.Id, keep.Id, keep.Id)).Error, Is.EqualTo(ServiceError.Invalid));
    }

    // ---------- photos ----------

    [Test]
    public async Task Photo_IsForItsReporterAndModerators_UntilItIsApproved()
    {
        var reporter = await AddWalkerAsync();
        var (moderator, other) = (await AddModeratorAsync(), await AddWalkerAsync());
        var photo = await AddPhotoAsync(await AddReportAsync(reporter.Id));

        Assert.Multiple(async () =>
        {
            Assert.That(await Photos.GetAsync(photo.Id, null), Is.Null);
            Assert.That(await Photos.GetAsync(photo.Id, other.Id), Is.Null);
            Assert.That(await Photos.GetAsync(photo.Id, reporter.Id), Has.Property("IsPublic").False);
            Assert.That(await Photos.GetAsync(photo.Id, moderator.Id), Has.Property("IsPublic").False);
        });

        await Moderation.ApprovePhotoAsync(moderator.Id, photo.Id);

        Assert.That(await Photos.GetAsync(photo.Id, null), Has.Property("IsPublic").True);
    }

    [Test]
    public async Task Photo_IsHidden_WhenTwoEstablishedPeopleFlagIt_AndAModeratorCanBringItBack()
    {
        // Arrange
        var moderator = await AddModeratorAsync();
        var photo = await AddPhotoAsync(await AddReportAsync((await AddWalkerAsync()).Id), PhotoStatus.Approved);
        var first = await AddWalkerAsync();

        // Act and Assert: one person, even twice, is not enough
        await Photos.FlagAsync(first.Id, photo.Id, PhotoFlagReason.Person);
        await Photos.FlagAsync(first.Id, photo.Id, PhotoFlagReason.Person);
        Assert.That(await Photos.GetAsync(photo.Id, null), Is.Not.Null);

        // a second one is
        await Photos.FlagAsync((await AddWalkerAsync()).Id, photo.Id, PhotoFlagReason.Person);
        Assert.That(await Photos.GetAsync(photo.Id, null), Is.Null);

        Reload();
        await Moderation.KeepPhotoAsync(moderator.Id, photo.Id);
        Assert.That(await Photos.GetAsync(photo.Id, null), Is.Not.Null);
        Assert.That(await Reload().PhotoFlags.AnyAsync(f => f.PhotoId == photo.Id), Is.False);
    }

    [Test]
    public async Task Photo_FlaggedByNewAccounts_NeedsMoreOfThem()
    {
        var photo = await AddPhotoAsync(await AddReportAsync(null), PhotoStatus.Approved);
        for (var i = 0; i < 3; i++)
        {
            await Photos.FlagAsync((await AddWalkerAsync(accountDays: 0)).Id, photo.Id, PhotoFlagReason.Person);
        }

        Assert.That(await Photos.GetAsync(photo.Id, null), Is.Not.Null, "three half flags weigh 1.5");

        await Photos.FlagAsync((await AddWalkerAsync(accountDays: 0)).Id, photo.Id, PhotoFlagReason.Person);
        Assert.That(await Photos.GetAsync(photo.Id, null), Is.Null);
    }

    [Test]
    public async Task PhotoQueue_ShowsWaitingAndFlaggedPhotosOfTheArea()
    {
        var moderator = await AddModeratorAsync(Makati);
        var waiting = await AddPhotoAsync(await AddReportAsync(null, areaCode: Makati));
        var flagged = await AddPhotoAsync(await AddReportAsync(null, areaCode: Makati), PhotoStatus.Approved);
        await AddPhotoAsync(await AddReportAsync(null));
        await Photos.FlagAsync((await AddWalkerAsync()).Id, flagged.Id, PhotoFlagReason.Person);

        var queue = await Moderation.GetPhotosAsync(moderator.Id, 1);

        Assert.That(queue.Waiting.Select(p => p.Id), Is.EqualTo(new[] { waiting.Id }));
        Assert.That(queue.Flagged.Select(p => p.Id), Is.EqualTo(new[] { flagged.Id }));
    }
}
