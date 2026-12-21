using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Reports;

[TestFixture]
public class ReportServiceTests : ReportDatabaseTest
{
    private IReportService Reports => Get<IReportService>();

    // ---------- sending ----------

    [Test]
    public async Task Create_keeps_the_spot_the_area_the_note_and_the_photo()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var form = Form(NewSpot());
        (form.Note, form.Photo) = ("  steps in the way ", Upload(MakePicture(200, 100)));

        // Act
        var result = await Reports.CreateAsync(walker.Id, form);

        // Assert
        var report = await Reload().Reports.Include(r => r.Photo).SingleAsync(r => r.Id == result.Value.Id);
        Assert.Multiple(() =>
        {
            Assert.That(report.Location.Y, Is.EqualTo(form.Latitude));
            Assert.That(report.Location.X, Is.EqualTo(form.Longitude));
            Assert.That(report.AreaCode, Is.EqualTo(Manila));
            Assert.That(report.Note, Is.EqualTo("steps in the way"));
            Assert.That(report.Status, Is.EqualTo(ReportStatus.Open));
            Assert.That(report.ExpiresAt, Is.GreaterThan(App.Clock.GetUtcNow()));
            Assert.That(report.Photo!.Status, Is.EqualTo(PhotoStatus.Pending));
        });
    }

    [Test]
    public async Task Create_twice_with_the_same_key_makes_one_report()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var form = Form(NewSpot());

        // Act
        var first = await Reports.CreateAsync(walker.Id, form);
        var second = await Reports.CreateAsync(walker.Id, form);

        // Assert
        Assert.That(second.Value, Is.EqualTo(first.Value));
        Assert.That(await Reload().Reports.CountAsync(r => r.ReporterId == walker.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Create_next_to_the_same_problem_joins_it_and_counts_as_still_there()
    {
        // Arrange
        var first = await AddWalkerAsync();
        var second = await AddWalkerAsync();
        var spot = NewSpot();
        var existing = await AddReportAsync(first.Id, spot: spot);

        // Act
        var form = Form((spot.Latitude + 20 * Meter, spot.Longitude));
        form.Photo = Upload(MakePicture(100, 100));
        var result = await Reports.CreateAsync(second.Id, form);

        // Assert
        Assert.That(result.Value.ShownId, Is.EqualTo(existing.Id));
        var kept = await Reload().Reports.Include(r => r.Votes).Include(r => r.Photo).SingleAsync(r => r.Id == existing.Id);
        Assert.That(kept.Votes.Single().Kind, Is.EqualTo(VoteKind.StillThere));
        Assert.That(kept.Photo, Is.Not.Null);
    }

    [Test]
    public async Task Photo_sent_with_a_joined_report_belongs_to_who_sent_it()
    {
        // Arrange
        var (first, second) = (await AddWalkerAsync(), await AddWalkerAsync());
        var spot = NewSpot();
        await AddReportAsync(first.Id, spot: spot);
        var form = Form(spot);
        form.Photo = Upload(MakePicture(100, 100));

        // Act
        var joined = await Reports.CreateAsync(second.Id, form);

        // Assert: until it is approved only the sender sees it, not the person whose report it joined.
        var photo = await Reload().ReportPhotos.AsNoTracking().SingleAsync(p => p.ReportId == joined.Value.ShownId);
        var photos = Get<IReportPhotoService>();
        Assert.That(photo.UploadedById, Is.EqualTo(second.Id));
        Assert.That(await photos.GetAsync(photo.Id, second.Id), Is.Not.Null);
        Assert.That(await photos.GetAsync(photo.Id, first.Id), Is.Null);
        Assert.That((await Reports.GetDetailsAsync(joined.Value.ShownId, second.Id))!.Photo, Is.Not.Null);
        Assert.That((await Reports.GetDetailsAsync(joined.Value.ShownId, first.Id))!.Photo, Is.Null);
    }

    [TestCase("blocked_sidewalk", 24, true)]
    [TestCase("blocked_sidewalk", 26, false)]
    [TestCase("no_curb_ramp", 14, true)]
    [TestCase("no_curb_ramp", 16, false)]
    public async Task Create_joins_only_within_the_distance_of_its_kind(string kind, double meters, bool joins)
    {
        // Arrange
        var spot = NewSpot();
        await AddReportAsync((await AddWalkerAsync()).Id, kind == "no_curb_ramp" ? ReportStatus.Pending : ReportStatus.Open, kind, spot);

        // Act
        var form = Form((spot.Latitude + meters / 111_195, spot.Longitude), kind);
        var result = await Reports.CreateAsync((await AddWalkerAsync()).Id, form);

        // Assert
        Assert.That(result.Value.HasJoined, Is.EqualTo(joins));
    }

    [Test]
    public async Task Create_by_a_new_account_waits_for_someone_else_to_confirm()
    {
        // Arrange
        var newcomer = await AddWalkerAsync(trust: 0, accountDays: 0);

        // Act
        var result = await Reports.CreateAsync(newcomer.Id, Form(NewSpot()));

        // Assert
        Assert.That((await Db.Reports.FindAsync(result.Value.Id))!.Status, Is.EqualTo(ReportStatus.Unconfirmed));
    }

    [Test]
    public async Task Create_when_many_unchecked_reports_arrive_in_one_place_is_held()
    {
        // Arrange: ten unchecked reports, too far apart to join, all in the last ten minutes.
        var (latitude, longitude) = (14.62, 121.0);
        for (var i = 0; i < 10; i++)
        {
            var report = await AddReportAsync(null, ReportStatus.Unconfirmed, spot: (latitude + i * 40 * Meter, longitude));
            report.CreatedAt = App.Clock.GetUtcNow();
        }

        await Db.SaveChangesAsync();

        // Act
        var newcomer = await AddWalkerAsync(trust: 0);
        var result = await Reports.CreateAsync(newcomer.Id, Form((latitude, longitude + 100 * Meter)));

        // Assert
        Assert.That(result.Value.IsHeld, Is.True);
        Assert.That(await Reports.GetDetailsAsync(result.Value.Id, viewerId: null), Is.Null);
    }

    [TestCase(0, 5, "report_error_daily")]
    [TestCase(30, 20, "report_error_daily")]
    public async Task Create_after_the_daily_limit_is_refused(double accountDays, int limit, string message)
    {
        // Arrange
        var walker = await AddWalkerAsync(accountDays: accountDays);
        for (var i = 0; i < limit; i++)
        {
            await AddReportAsync(walker.Id, ReportStatus.Cleared);
        }

        // Act
        var result = await Reports.CreateAsync(walker.Id, Form(NewSpot()));

        // Assert
        Assert.That((result.Succeeded, result.MessageKey), Is.EqualTo((false, message)));
    }

    [Test]
    public async Task Create_five_times_in_ten_minutes_asks_to_wait()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.That((await Reports.CreateAsync(walker.Id, Form(NewSpot()))).Succeeded, Is.True);
        }

        // Act
        var result = await Reports.CreateAsync(walker.Id, Form(NewSpot()));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("report_error_busy"));
    }

    [Test]
    public async Task Create_outside_the_philippines_is_refused_at_the_spot()
    {
        // Act
        var result = await Reports.CreateAsync((await AddWalkerAsync()).Id, Form((51.5, 0)));

        // Assert
        Assert.That(result.FieldErrors, Contains.Key(nameof(ReportForm.Latitude)));
    }

    [Test]
    public async Task Create_with_a_file_that_is_no_picture_stores_nothing()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var form = Form(NewSpot());
        form.Photo = Upload("not a picture"u8.ToArray());

        // Act
        var result = await Reports.CreateAsync(walker.Id, form);

        // Assert
        Assert.That(result.FieldErrors, Contains.Key(nameof(ReportForm.Photo)));
        Assert.That(await Db.Reports.AnyAsync(r => r.ReporterId == walker.Id), Is.False);
    }

    // ---------- who sees what ----------

    [Test]
    public async Task Details_for_others_hide_the_note_the_time_and_the_exact_spot()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var report = await AddReportAsync(reporter.Id, spot: (14.601234, 120.991234));

        // Act
        var forOthers = await Reports.GetDetailsAsync(report.Id, (await AddWalkerAsync()).Id);
        var forReporter = await Reports.GetDetailsAsync(report.Id, reporter.Id);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(forOthers, Has.Property("Note").Null.And.Property("SentAt").Null.And.Property("Latitude").EqualTo(14.6012));
            Assert.That(forReporter, Has.Property("Note").EqualTo("a note").And.Property("Latitude").EqualTo(14.601234));
        });
    }

    [TestCase(ReportStatus.Held)]
    [TestCase(ReportStatus.Rejected)]
    public async Task Details_of_a_hidden_report_are_for_its_reporter_only(ReportStatus status)
    {
        // Act
        var reporter = await AddWalkerAsync();
        var report = await AddReportAsync(reporter.Id, status);

        // Assert
        Assert.That(await Reports.GetDetailsAsync(report.Id, (await AddWalkerAsync()).Id), Is.Null);
        Assert.That(await Reports.GetDetailsAsync(report.Id, reporter.Id), Is.Not.Null);
    }

    [Test]
    public async Task List_is_the_same_from_every_spot_inside_one_rounded_square()
    {
        // Arrange: reports a few meters apart, right where the list ends 2 km north of the visitor.
        var square = (Latitude: 14.5, Longitude: 121.03);
        for (var i = 0; i < 6; i++)
        {
            await AddReportAsync(null, spot: (square.Latitude + 0.01796 + i * 0.00006, square.Longitude + i * 0.00003), areaCode: Makati);
        }

        // Act: someone tries to find the real spots by asking from slightly different places.
        var answers = new List<Guid[]>();
        foreach (var north in new[] { -0.00009, -0.00004, 0, 0.00005, 0.00009 })
        {
            foreach (var east in new[] { -0.00009, 0, 0.00009 })
            {
                var page = await Reports.GetListAsync(new ReportFilter
                {
                    Kind = "blocked_sidewalk", Latitude = square.Latitude + north, Longitude = square.Longitude + east
                });
                answers.Add([.. page.Reports.Select(r => r.Id)]);
            }
        }

        // Assert
        Assert.That(answers[0], Is.Not.Empty.And.Length.LessThan(6), "the edge of the list runs between these reports");
        Assert.That(answers, Is.All.EqualTo(answers[0]));
    }

    [Test]
    public async Task List_filters_by_kind_area_state_and_distance()
    {
        // Arrange: no other test here lists floods.
        var spot = NewSpot();
        var open = await AddReportAsync(null, kind: "flooding", spot: spot);
        var ended = await AddReportAsync(null, ReportStatus.Cleared, "flooding", spot);
        var doubtful = await AddReportAsync(null, ReportStatus.Unconfirmed, "flooding", (14.67, 121.05), Makati);
        var held = await AddReportAsync(null, ReportStatus.Held, "flooding", spot);
        await Get<IReportVoteService>().CastAsync(
            (await AddWalkerAsync()).Id, open.Id, VoteKind.StillThere, spot.Latitude, spot.Longitude);
        var unseen = await AddReportAsync(null, kind: "flooding", spot: (14.52, 121.05), areaCode: Makati);

        async Task<IEnumerable<Guid>> ListAsync(ReportFilter filter) => (await Reports.GetListAsync(filter)).Reports.Select(r => r.Id);
        ReportFilter Floods(ReportFilterState state = ReportFilterState.Active) => new() { Kind = "flooding", State = state };

        // Act and Assert
        var near = Floods();
        (near.Latitude, near.Longitude) = (spot.Latitude, spot.Longitude);
        var inMakati = Floods();
        inMakati.Area = Makati;
        Assert.Multiple(async () =>
        {
            Assert.That(await ListAsync(Floods()), Is.EquivalentTo(new[] { open.Id, doubtful.Id, unseen.Id }));
            Assert.That(await ListAsync(Floods(ReportFilterState.Confirmed)), Is.EqualTo(new[] { open.Id }));
            Assert.That(await ListAsync(Floods(ReportFilterState.Unchecked)), Is.EquivalentTo(new[] { doubtful.Id, unseen.Id }), "nobody answered yet");
            Assert.That(await ListAsync(Floods(ReportFilterState.Ended)), Is.EqualTo(new[] { ended.Id }));
            Assert.That(await ListAsync(near), Is.EqualTo(new[] { open.Id }));
            Assert.That(await ListAsync(inMakati), Is.EquivalentTo(new[] { doubtful.Id, unseen.Id }));
        });
        Assert.That(held.Status, Is.EqualTo(ReportStatus.Held));
    }

    [Test]
    public async Task List_has_pages_and_a_page_beyond_the_end_shows_the_last_one()
    {
        // Arrange
        for (var i = 0; i < 21; i++)
        {
            await AddReportAsync(null, kind: "broken_surface", status: ReportStatus.Pending);
        }

        // Act
        var first = await Reports.GetListAsync(new ReportFilter { Kind = "broken_surface" });
        var beyond = await Reports.GetListAsync(new ReportFilter { Kind = "broken_surface", Page = 99 });

        // Assert
        Assert.That(first.Reports, Has.Count.EqualTo(20));
        Assert.That(beyond.Reports, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Mine_shows_an_update_once()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        report.HasUnseenUpdate = true;
        await Db.SaveChangesAsync();
        await AddReportAsync((await AddWalkerAsync()).Id);

        // Act
        var first = await Reports.GetMineAsync(walker.Id, 1);
        var second = await Reports.GetMineAsync(walker.Id, 1);

        // Assert
        Assert.That(first.Reports.Single().HasUpdate, Is.True);
        Assert.That(second.Reports.Single().HasUpdate, Is.False);
    }

    // ---------- changing and deleting ----------

    [Test]
    public async Task Edit_by_the_reporter_changes_the_report()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var sent = await Reports.CreateAsync(walker.Id, Form(NewSpot()));
        Reload();
        var form = (await Reports.GetForEditAsync(walker.Id, sent.Value.Id)).Value;

        // Act
        (form.Note, form.KindCode) = ("changed", "no_curb_ramp");
        var result = await Reports.UpdateAsync(walker.Id, sent.Value.Id, form);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var report = await Reload().Reports.SingleAsync(r => r.Id == sent.Value.Id);
        Assert.That((report.Note, report.Tier, report.Status, report.ExpiresAt),
            Is.EqualTo(("changed", ProblemTier.Permanent, ReportStatus.Pending, (DateTimeOffset?)null)));
    }

    [Test]
    public async Task Edit_from_an_old_page_is_refused_before_the_photo_is_opened()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var oldPage = (await Reports.GetForEditAsync(walker.Id, report.Id)).Value;
        report.Note = "from another tab";
        await Db.SaveChangesAsync();
        Reload();

        // Act: opening this file would complain about the file, not about the page.
        oldPage.Photo = Upload("not a picture"u8.ToArray());
        var result = await Reports.UpdateAsync(walker.Id, report.Id, oldPage);

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("report_error_changed"));
    }

    [Test]
    public async Task PhotosOfOneDay_are_limited_also_when_a_report_is_only_changed()
    {
        // Arrange: everything but the last photo of the day is used up.
        var (walker, neighbor) = (await AddWalkerAsync(), await AddWalkerAsync());
        var sent = await Reports.CreateAsync(walker.Id, Form(NewSpot()));
        for (var i = 0; i < PhotoLimit.PhotosPerDay - 1; i++)
        {
            Get<PhotoLimit>().TryTake(walker.Id);
        }

        async Task<ServiceResult> ChangePhotoAsync()
        {
            Reload();
            var form = (await Reports.GetForEditAsync(walker.Id, sent.Value.Id)).Value;
            form.Photo = Upload(MakePicture(100, 100));
            return await Reports.UpdateAsync(walker.Id, sent.Value.Id, form);
        }

        // Act
        var last = await ChangePhotoAsync();
        var tooMany = await ChangePhotoAsync();

        // Assert
        Assert.That(last.Succeeded, Is.True, last.MessageKey);
        Assert.That(tooMany.FieldErrors["Photo"], Is.EqualTo("report_photo_error_daily"));
        Assert.That(Get<PhotoLimit>().TryTake(neighbor.Id), Is.True, "everybody has their own limit");
    }

    [Test]
    public async Task Edit_from_an_old_page_is_refused_instead_of_overwriting()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var oldPage = (await Reports.GetForEditAsync(walker.Id, report.Id)).Value;
        report.Note = "from another tab";
        await Db.SaveChangesAsync();
        Reload();

        // Act
        var result = await Reports.UpdateAsync(walker.Id, report.Id, oldPage);

        // Assert
        Assert.That((result.Error, result.MessageKey), Is.EqualTo((ServiceError.Conflict, "report_error_changed")));
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.Note, Is.EqualTo("from another tab"));
    }

    [Test]
    public async Task EditAndDelete_by_another_user_do_not_find_the_report()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);
        var other = await AddWalkerAsync();

        // Act
        var edit = await Reports.GetForEditAsync(other.Id, report.Id);
        var delete = await Reports.DeleteAsync(other.Id, report.Id, report.RowVersion);

        // Assert
        Assert.That((edit.Error, delete.Error), Is.EqualTo((ServiceError.NotFound, ServiceError.NotFound)));
        Assert.That(await Reload().Reports.AnyAsync(r => r.Id == report.Id), Is.True);
    }

    [Test]
    public async Task EditAndDelete_after_someone_answered_are_refused()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        await Get<IReportVoteService>().CastAsync(
            (await AddWalkerAsync()).Id, report.Id, VoteKind.StillThere, report.Location.Y, report.Location.X);

        // Act
        var edit = await Reports.GetForEditAsync(walker.Id, report.Id);
        var delete = await Reports.DeleteAsync(walker.Id, report.Id, report.RowVersion);

        // Assert
        Assert.That((edit.MessageKey, delete.MessageKey), Is.EqualTo(("report_error_checked", "report_error_checked")));
    }

    [Test]
    public async Task Delete_by_the_reporter_removes_the_report_and_its_photo()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var photo = await AddPhotoAsync(report);
        Reload();
        var page = (await Reports.GetForDeleteAsync(walker.Id, report.Id)).Value;

        // Act
        var result = await Reports.DeleteAsync(walker.Id, report.Id, page.RowVersion);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        Assert.That(await Reload().Reports.AnyAsync(r => r.Id == report.Id), Is.False);
        Assert.That(await Db.ReportPhotos.AnyAsync(p => p.Id == photo.Id), Is.False);
    }

    // ---------- expiry ----------

    [Test]
    public async Task Expiry_closes_a_temporary_report_only_when_its_time_is_up()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var photo = await AddPhotoAsync(report);
        var lasting = await AddReportAsync(walker.Id, ReportStatus.Pending, "no_curb_ramp");

        // Act and Assert: one minute before
        report.ExpiresAt = App.Clock.GetUtcNow().AddMinutes(1);
        await Db.SaveChangesAsync();
        await Get<IReportExpiry>().CloseExpiredAsync();
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.ClosedAt, Is.Null);

        // and after
        App.Clock.Advance(TimeSpan.FromMinutes(1));
        await Get<IReportExpiry>().CloseExpiredAsync();
        var closed = (await Reload().Reports.FindAsync(report.Id))!;
        Assert.That(closed.ClosedAt, Is.EqualTo(closed.ExpiresAt));
        Assert.That(closed.HasUnseenUpdate, Is.True);
        Assert.That(await Db.ReportPhotos.AnyAsync(p => p.Id == photo.Id), Is.False, "nobody needs to check this photo now");
        Assert.That((await Db.Reports.FindAsync(lasting.Id))!.ClosedAt, Is.Null);
    }

    [Test]
    public async Task Map_shows_live_reports_of_the_square_and_only_confirmed_floods()
    {
        // Arrange
        var spot = NewSpot();
        var flood = await AddReportAsync(null, kind: "flooding", spot: spot);
        var doubtful = await AddReportAsync(null, ReportStatus.Unconfirmed, "flooding", (spot.Latitude + 60 * Meter, spot.Longitude));
        var held = await AddReportAsync(null, ReportStatus.Held, spot: spot);
        var cell = MapCell.At(spot.Latitude, spot.Longitude)!;

        // Act
        var reports = await Reports.GetForMapAsync(cell);
        var floods = await Reports.GetFloodsAsync(cell);

        // Assert
        Assert.That(reports.Select(r => r.Id), Does.Contain(flood.Id).And.Contain(doubtful.Id).And.Not.Contain(held.Id));
        Assert.That(floods, Does.Contain(new MapFlood(ReportRules.SnapTo(spot.Longitude, 0.0004), ReportRules.SnapTo(spot.Latitude, 0.0004))));
        Assert.That(floods.Any(f => Math.Abs(f.Lat - doubtful.Location.Y) < 0.0002 && f.Lon == ReportRules.SnapTo(spot.Longitude, 0.0004)
            && f.Lat != ReportRules.SnapTo(spot.Latitude, 0.0004)), Is.False);
    }
}
