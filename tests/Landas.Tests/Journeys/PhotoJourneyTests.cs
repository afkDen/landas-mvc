using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Landas.Tests.Journeys;

/// <summary>A picture from the walker's phone to the public map: checks on upload, moderators, flags.</summary>
[TestFixture]
public class PhotoJourneyTests : JourneyTest
{
    [Test]
    public async Task A_photo_is_cleaned_checked_by_a_moderator_hidden_by_flags_and_erased_when_refused()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var moderator = await AddStaffAsync(StaffRole.Moderator, Manila);
        var faraway = await AddStaffAsync(StaffRole.Moderator, Makati);
        var (flagOne, flagTwo) = (await AddWalkerAsync(), await AddWalkerAsync());
        using var phone = await App.CreateBrowserForAsync(reporter);
        using var review = await App.CreateBrowserForAsync(moderator);
        using var awayReview = await App.CreateBrowserForAsync(faraway);
        using var firstFlagger = await App.CreateBrowserForAsync(flagOne);
        using var secondFlagger = await App.CreateBrowserForAsync(flagTwo);
        using var visitor = App.CreateBrowser();

        async Task<HttpResponseMessage> SendAsync(byte[]? picture, string name = "street.jpg", string note = "photo test")
        {
            var form = new MultipartFormDataContent { { new StringContent(await phone.GetTokenAsync("/reports/create")), "__RequestVerificationToken" } };
            foreach (var (field, value) in ReportFields("no_curb_ramp", NewSpot(), note))
            {
                form.Add(new StringContent(value), field);
            }

            if (picture is not null)
            {
                form.Add(new ByteArrayContent(picture), "Photo", name);
            }

            return await phone.PostAsync("/reports/create", form);
        }

        // Act: files that are not pictures, too small, too large or an unusual format.
        using var text = await SendAsync("this is a text file"u8.ToArray(), "street.jpg", "text file");
        using var gif = await SendAsync("GIF89a"u8.ToArray().Concat(new byte[200]).ToArray(), "street.gif", "gif file");
        using var tiny = await SendAsync(Picture(30, 30), "tiny.jpg", "tiny");
        using var huge = await SendAsync(new byte[10 * 1024 * 1024 + 1], "huge.jpg", "huge");

        // Assert
        foreach (var refused in new[] { text, gif, tiny, huge })
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.OK), "the form comes back with a message");
        }

        Assert.That(await Db.Reports.AnyAsync(r => r.ReporterId == reporter.Id), Is.False, "nothing was saved");
        Assert.That(await Db.ReportPhotos.AnyAsync(p => p.UploadedById == reporter.Id), Is.False);

        // Act: a large photo is accepted and cleaned.
        using var sent = await SendAsync(Picture(3200, 2400), "wide.jpg", "wide photo");
        var report = await Db.Reports.Include(r => r.Photo).SingleAsync(r => r.ReporterId == reporter.Id);
        var photo = report.Photo!;

        // Assert
        Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((photo.Status, photo.ContentType), Is.EqualTo((PhotoStatus.Pending, "image/jpeg")));
        Assert.That(Math.Max(photo.Width, photo.Height), Is.LessThanOrEqualTo(1600), "scaled down");
        Assert.That(photo.Content.Length, Is.LessThanOrEqualTo(ReportPhoto.MaxBytes));
        using (var stored = SKBitmap.Decode(photo.Content))
        {
            Assert.That((stored.Width, stored.Height), Is.EqualTo((photo.Width, photo.Height)), "the stored file is the redrawn picture");
        }

        // Act: who may see it while it waits.
        using var hidden = await visitor.GetAsync($"/reports/photos/{photo.Id}");
        using var own = await phone.GetAsync($"/reports/photos/{photo.Id}");
        var queue = await review.GetStringAsync("/moderation/photos");
        var awayQueue = await awayReview.GetStringAsync("/moderation/photos");

        // Assert
        Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(own.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(own.Headers.CacheControl!.NoStore, Is.True);
        Assert.That(queue, Does.Contain(photo.Id.ToString()));
        Assert.That(awayQueue, Does.Not.Contain(photo.Id.ToString()), "a moderator of another city does not see it");

        // Act: the moderator must tick the box about faces; another city's moderator cannot decide.
        var approve = $"/moderation/photos/{photo.Id}/approve";
        using var unticked = await review.PostFormAsync("/moderation/photos", approve);
        using var farApprove = await awayReview.PostFormAsync("/account/manage", approve, ("Checked", "true"));
        var stillWaiting = (await Reload().ReportPhotos.FindAsync(photo.Id))!.Status;
        using var approved = await review.PostFormAsync("/moderation/photos", approve, ("Checked", "true"));
        using var shown = await visitor.GetAsync($"/reports/photos/{photo.Id}");

        // Assert
        Assert.That(stillWaiting, Is.EqualTo(PhotoStatus.Pending));
        Assert.That(farApprove.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(approved.Headers.Location!.ToString(), Is.EqualTo("/moderation/photos"));
        Assert.That((await Reload().ReportPhotos.FindAsync(photo.Id))!.Status, Is.EqualTo(PhotoStatus.Approved));
        Assert.That(shown.Content.Headers.ContentType!.MediaType, Is.EqualTo("image/jpeg"));
        Assert.That(shown.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));

        // Act: two people flag it, one of them twice.
        var flag = $"/reports/photos/{photo.Id}/flag";
        using var firstFlag = await firstFlagger.PostFormAsync($"/reports/details/{report.Id}", flag, ("reportId", report.Id.ToString()), ("reason", "Private"));
        using var sameAgain = await firstFlagger.PostFormAsync($"/reports/details/{report.Id}", flag, ("reportId", report.Id.ToString()), ("reason", "Private"));
        using var noReason = await secondFlagger.PostFormAsync($"/reports/details/{report.Id}", flag, ("reportId", report.Id.ToString()));
        var afterOne = (await Reload().ReportPhotos.FindAsync(photo.Id))!.HiddenAt;
        using var secondFlag = await secondFlagger.PostFormAsync($"/reports/details/{report.Id}", flag, ("reportId", report.Id.ToString()), ("reason", "Person"));
        using var gone = await visitor.GetAsync($"/reports/photos/{photo.Id}");

        // Assert
        Assert.That(new[] { firstFlag, sameAgain, secondFlag }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Db.PhotoFlags.CountAsync(f => f.PhotoId == photo.Id), Is.EqualTo(2), "one flag per person");
        Assert.That(afterOne, Is.Null, "one flag is not enough");
        Assert.That((await Reload().ReportPhotos.FindAsync(photo.Id))!.HiddenAt, Is.Not.Null);
        Assert.That(gone.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "hidden at once, before any moderator looks");
        Assert.That(await review.GetStringAsync("/moderation/photos"), Does.Contain(photo.Id.ToString()), "it waits for a moderator");

        // Act: the moderator keeps it; flags are cleared and it shows again.
        using var kept = await review.PostFormAsync("/moderation/photos", $"/moderation/photos/{photo.Id}/keep");
        using var back = await visitor.GetAsync($"/reports/photos/{photo.Id}");

        // Assert
        Assert.That(kept.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Reload().PhotoFlags.AnyAsync(f => f.PhotoId == photo.Id), Is.False);
        Assert.That(back.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act: a second photo is refused by the moderator and erased.
        using var second = await SendAsync(Picture(400, 300), "second.jpg", "second photo");
        var secondPhoto = await Db.ReportPhotos.SingleAsync(p => p.Report!.Note == "second photo");
        using var rejectPage = await review.GetAsync($"/moderation/photos/{secondPhoto.Id}/reject");
        using var rejected = await review.PostFormAsync($"/moderation/photos/{secondPhoto.Id}/reject", $"/moderation/photos/{secondPhoto.Id}/reject");
        using var afterReject = await phone.GetAsync($"/reports/photos/{secondPhoto.Id}");

        // Assert
        Assert.That(rejectPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var erased = await Reload().ReportPhotos.SingleAsync(p => p.Id == secondPhoto.Id);
        Assert.That((erased.Status, erased.Width, erased.Height), Is.EqualTo((PhotoStatus.Rejected, 0, 0)));
        Assert.That(erased.Content.Length, Is.LessThan(100), "the picture itself is gone");
        Assert.That(afterReject.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == moderator.Id).Select(a => a.Action).Distinct().ToListAsync(),
            Is.EquivalentTo(new[] { "photo.approve", "photo.keep", "photo.reject" }));
    }

    [Test]
    public async Task A_held_report_is_approved_or_refused_by_a_moderator_of_its_city_and_the_reporters_trust_follows()
    {
        // Arrange
        var (kept, dropped) = (await AddWalkerAsync(trust: 10), await AddWalkerAsync(trust: 10));
        var moderator = await AddStaffAsync(StaffRole.Moderator, Manila);
        var faraway = await AddStaffAsync(StaffRole.Moderator, Makati);
        using var review = await App.CreateBrowserForAsync(moderator);
        using var awayReview = await App.CreateBrowserForAsync(faraway);
        using var walker = await App.CreateBrowserForAsync(await AddWalkerAsync());
        var (first, second) = (await HeldReportAsync(kept), await HeldReportAsync(dropped));

        // Act
        var queue = await review.GetStringAsync("/moderation");
        using var wrongCity = await awayReview.PostFormAsync("/account/manage", $"/moderation/reports/{first.Id}/approve");
        using var byWalker = await walker.PostFormAsync("/account/manage", $"/moderation/reports/{first.Id}/approve");
        using var approved = await review.PostFormAsync("/moderation", $"/moderation/reports/{first.Id}/approve");
        using var askReject = await review.GetAsync($"/moderation/reports/{second.Id}/reject");
        using var rejected = await review.PostFormAsync($"/moderation/reports/{second.Id}/reject", $"/moderation/reports/{second.Id}/reject");
        using var decidedTwice = await review.PostFormAsync("/account/manage", $"/moderation/reports/{second.Id}/approve");

        // Assert
        Assert.That(queue, Does.Contain(first.Id.ToString()).And.Contain(second.Id.ToString()));
        Assert.That(wrongCity.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(byWalker.Headers.Location!.ToString(), Does.Contain("/error/403"));
        Assert.That(approved.Headers.Location!.ToString(), Is.EqualTo("/moderation"));
        Assert.That(askReject.StatusCode, Is.EqualTo(HttpStatusCode.OK), "refusing asks first");
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Reports.FindAsync(first.Id))!.Status, Is.EqualTo(ReportStatus.Verified));
        var refused = (await Reload().Reports.FindAsync(second.Id))!;
        Assert.That((refused.Status, refused.ClosedAt is not null), Is.EqualTo((ReportStatus.Rejected, true)));
        Assert.That(decidedTwice.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Reports.FindAsync(second.Id))!.Status, Is.EqualTo(ReportStatus.Rejected), "a decision stays");
        Assert.That((await Db.Users.FindAsync(kept.Id))!.Trust, Is.GreaterThan(10), "an approved report raises trust");
        Assert.That((await Db.Users.FindAsync(dropped.Id))!.Trust, Is.LessThan(10), "a refused report lowers it");
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == moderator.Id).Select(a => a.Action).ToListAsync(),
            Is.EquivalentTo(new[] { "report.approve", "report.reject" }));
    }

    private async Task<Report> HeldReportAsync(ApplicationUser reporter)
    {
        var (latitude, longitude) = NewSpot();
        var report = new Report
        {
            ReporterId = reporter.Id, KindCode = "no_curb_ramp", Tier = ProblemTier.Permanent, Status = ReportStatus.Held,
            Location = Landas.Web.Services.Geo.GeoShapes.Point(longitude, latitude), AreaCode = Manila, Note = "held for review",
            CreatedAt = App.Clock.GetUtcNow().AddMinutes(-5)
        };
        Db.Reports.Add(report);
        await Db.SaveChangesAsync();
        return report;
    }

    private static byte[] Picture(int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.DarkOrange);
        using var noise = new SKPaint { Color = SKColors.Navy };
        for (var i = 0; i < 400; i++)
        {
            surface.Canvas.DrawCircle(Random.Shared.Next(width), Random.Shared.Next(height), Random.Shared.Next(3, 30), noise);
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }
}
