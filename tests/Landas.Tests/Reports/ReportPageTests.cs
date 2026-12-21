using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Reports;

/// <summary>The pages and the JSON for the map, used the way a browser uses them.</summary>
[TestFixture]
public class ReportPageTests : ReportDatabaseTest
{
    private static string Text(double number) => number.ToString(CultureInfo.InvariantCulture);

    private static (string, string)[] Fields((double Latitude, double Longitude) spot, string note = "") =>
        [("KindCode", "blocked_sidewalk"), ("Latitude", Text(spot.Latitude)), ("Longitude", Text(spot.Longitude)), ("Note", note),
            ("SubmissionKey", Guid.NewGuid().ToString())];

    [Test]
    public async Task ReportForm_sends_a_report_then_shows_it_with_one_message()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);

        // Act
        var response = await browser.PostFormAsync("/reports/create", "/reports/create", Fields(NewSpot(), "by the gate"));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        var report = await Reload().Reports.SingleAsync(r => r.ReporterId == walker.Id);
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/reports/details/{report.Id}"));
        Assert.That(await browser.GetStringAsync(response.Headers.Location), Does.Contain("by the gate"));
        Assert.That(await browser.GetStringAsync("/reports/mine"), Does.Contain(report.Id.ToString()));
    }

    [Test]
    public async Task ReportForm_with_a_photo_file_stores_the_photo()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);
        var form = new MultipartFormDataContent { { new StringContent(await browser.GetTokenAsync("/reports/create")), "__RequestVerificationToken" } };
        foreach (var (name, value) in Fields(NewSpot()))
        {
            form.Add(new StringContent(value), name);
        }

        form.Add(new ByteArrayContent(MakePicture(120, 90)), "Photo", "street.jpg");

        // Act
        var response = await browser.PostAsync("/reports/create", form);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Db.ReportPhotos.AnyAsync(p => p.Report!.ReporterId == walker.Id), Is.True);
    }

    [Test]
    public async Task ReportForm_left_empty_shows_what_is_missing()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var browser = await App.CreateBrowserForAsync(walker);

        // Act
        var response = await browser.PostFormAsync("/reports/create", "/reports/create");

        // Assert
        var page = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(page, Does.Contain("field-validation-error"));
        Assert.That(await Db.Reports.AnyAsync(r => r.ReporterId == walker.Id), Is.False);
    }

    [Test]
    public async Task ReportForm_without_the_form_token_is_refused()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddWalkerAsync());

        // Act
        var response = await browser.PostAsync("/reports/create", new FormUrlEncodedContent([]));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("/reports/create")]
    [TestCase("/reports/mine")]
    [TestCase("/moderation")]
    public async Task PrivatePages_when_signed_out_lead_to_sign_in(string page)
    {
        // Act
        var response = await App.CreateBrowser().GetAsync(page);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.ToString(), Does.Contain("/account/login"));
    }

    [Test]
    public async Task EditThenDelete_work_from_the_reporters_pages()
    {
        // Arrange
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var browser = await App.CreateBrowserForAsync(walker);
        var fields = Fields((report.Location.Y, report.Location.X), "new words").Append(("RowVersion", Convert.ToBase64String(report.RowVersion)));

        // Act and Assert
        var edited = await browser.PostFormAsync($"/reports/edit/{report.Id}", $"/reports/edit/{report.Id}", [.. fields]);
        Assert.That(edited.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var stored = (await Reload().Reports.FindAsync(report.Id))!;
        Assert.That(stored.Note, Is.EqualTo("new words"));

        var deleted = await browser.PostFormAsync(
            $"/reports/delete/{report.Id}", $"/reports/delete/{report.Id}", ("RowVersion", Convert.ToBase64String(stored.RowVersion)));
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/reports/mine"));
        Assert.That(await Reload().Reports.AnyAsync(r => r.Id == report.Id), Is.False);
    }

    [Test]
    public async Task EditPage_of_another_persons_report_is_not_found()
    {
        // Act
        var report = await AddReportAsync((await AddWalkerAsync()).Id);
        var browser = await App.CreateBrowserForAsync(await AddWalkerAsync());

        // Assert
        Assert.That((await browser.GetAsync($"/reports/edit/{report.Id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task AnswerForm_gone_closes_the_report()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id);
        var browser = await App.CreateBrowserForAsync(await AddWalkerAsync());

        // Act
        var response = await browser.PostFormAsync($"/reports/details/{report.Id}", $"/reports/answer/{report.Id}",
            ("Answer", "Cleared"), ("Latitude", Text(report.Location.Y)), ("Longitude", Text(report.Location.X)));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.Status, Is.EqualTo(ReportStatus.Cleared));
    }

    [Test]
    public async Task ReviewPage_approves_a_held_report_and_is_closed_to_walkers()
    {
        // Arrange
        var report = await AddReportAsync((await AddWalkerAsync()).Id, ReportStatus.Held);
        var moderator = await App.CreateBrowserForAsync(await AddModeratorAsync());
        var walker = await App.CreateBrowserForAsync(await AddWalkerAsync());

        // Act
        var refused = await walker.GetAsync("/moderation");
        var response = await moderator.PostFormAsync("/moderation", $"/moderation/reports/{report.Id}/approve");

        // Assert
        Assert.That(refused.IsSuccessStatusCode, Is.False);
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/moderation"));
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.Status, Is.EqualTo(ReportStatus.Open));
    }

    [Test]
    public async Task ReviewPages_for_photos_and_duplicates_lead_through_their_questions()
    {
        // Arrange
        var keep = await AddReportAsync(null);
        var duplicate = await AddReportAsync(null, spot: (keep.Location.Y + 10 * Meter, keep.Location.X));
        var photo = await AddPhotoAsync(keep);
        var browser = await App.CreateBrowserForAsync(await AddModeratorAsync());
        var merge = $"/moderation/duplicates/merge?FirstId={keep.Id}&SecondId={duplicate.Id}&KeepId={keep.Id}";

        // Act
        Assert.That(await browser.GetStringAsync("/moderation/photos"), Does.Contain(photo.Id.ToString()));
        await browser.PostFormAsync("/moderation/photos", $"/moderation/photos/{photo.Id}/approve");
        var unticked = (await Reload().ReportPhotos.FindAsync(photo.Id))!.Status;
        await browser.PostFormAsync("/moderation/photos", $"/moderation/photos/{photo.Id}/approve", ("Checked", "true"));
        await browser.PostFormAsync(merge, "/moderation/duplicates/merge",
            ("FirstId", keep.Id.ToString()), ("SecondId", duplicate.Id.ToString()), ("KeepId", keep.Id.ToString()));

        // Assert
        Assert.That(unticked, Is.EqualTo(PhotoStatus.Pending), "the box about faces was not ticked");
        Assert.That((await Reload().ReportPhotos.FindAsync(photo.Id))!.Status, Is.EqualTo(PhotoStatus.Approved));
        Assert.That((await Db.Reports.FindAsync(duplicate.Id))!.MergedIntoId, Is.EqualTo(keep.Id));
    }

    [Test]
    public async Task PhotoAddress_serves_only_a_picture_and_keeps_a_private_one_out_of_caches()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var waiting = await AddPhotoAsync(await AddReportAsync(reporter.Id));
        var approved = await AddPhotoAsync(await AddReportAsync(reporter.Id), PhotoStatus.Approved);

        // Act
        var hidden = await App.CreateBrowser().GetAsync($"/reports/photos/{waiting.Id}");
        var own = await (await App.CreateBrowserForAsync(reporter)).GetAsync($"/reports/photos/{waiting.Id}");
        var shown = await App.CreateBrowser().GetAsync($"/reports/photos/{approved.Id}");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(own.Headers.CacheControl!.NoStore, Is.True);
            Assert.That(shown.Content.Headers.ContentType!.MediaType, Is.EqualTo("image/jpeg"));
            Assert.That(shown.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
        });
    }

    // ---------- JSON for the map ----------

    [Test]
    public async Task Api_for_a_square_lists_reports_without_reporter_or_time()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var spot = NewSpot();
        var report = await AddReportAsync(reporter.Id, spot: spot);

        // Act
        var answer = await App.CreateBrowser().GetStringAsync($"/api/reports?cell={MapCell.At(spot.Latitude, spot.Longitude)!.Id}");

        // Assert
        var row = JsonDocument.Parse(answer).RootElement.GetProperty("reports").EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == report.Id);
        Assert.That(row.EnumerateObject().Select(p => p.Name), Is.EqualTo(new[] { "id", "hazard", "lasting", "confirmed", "lon", "lat" }));
        Assert.That(answer, Does.Not.Contain(reporter.Id.ToString()).And.Not.Contain("a note"));
    }

    [Test]
    public async Task Api_for_one_report_says_what_the_map_needs_and_nothing_else()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var report = await AddReportAsync(reporter.Id);
        await AddPhotoAsync(report);

        // Act
        var answer = await App.CreateBrowser().GetFromJsonAsync<JsonElement>($"/api/reports/{report.Id}");

        // Assert
        Assert.That(answer.EnumerateObject().Select(p => p.Name),
            Is.EqualTo(new[] { "id", "hazard", "lasting", "state", "lon", "lat", "photo", "yours" }));
        Assert.That(answer.GetProperty("state").GetString(), Is.EqualTo("confirmed"));
        Assert.That(answer.GetProperty("photo").ValueKind, Is.EqualTo(JsonValueKind.Null), "nobody approved the photo yet");
    }

    [Test]
    public async Task Api_with_a_bad_square_or_a_hidden_report_gives_an_error()
    {
        // Act
        var held = await AddReportAsync(null, ReportStatus.Held);

        // Assert
        Assert.That((await App.CreateBrowser().GetAsync("/api/reports?cell=nowhere")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await App.CreateBrowser().GetAsync($"/api/reports/{held.Id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task ApiVote_needs_a_session_and_a_token_and_never_says_why_it_did_not_count()
    {
        // Arrange
        var reporter = await AddWalkerAsync();
        var report = await AddReportAsync(reporter.Id);
        var browser = await App.CreateBrowserForAsync(reporter);
        var vote = new { answer = "no", lat = report.Location.Y, lon = report.Location.X };
        var address = $"/api/reports/{report.Id}/votes";

        // Act
        var visitor = App.CreateBrowser();
        visitor.DefaultRequestHeaders.Add("RequestVerificationToken", await visitor.GetTokenAsync("/settings"));
        var signedOut = await visitor.PostAsJsonAsync(address, vote);
        var withoutToken = await browser.PostAsJsonAsync(address, vote);
        browser.DefaultRequestHeaders.Add("RequestVerificationToken", await browser.GetTokenAsync("/reports/create"));
        var own = await browser.PostAsJsonAsync(address, vote);
        var wrong = await browser.PostAsJsonAsync(address, new { answer = "maybe", lat = 1, lon = 2 });

        // Assert
        Assert.Multiple(async () =>
        {
            Assert.That(signedOut.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(withoutToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await own.Content.ReadAsStringAsync(), Is.EqualTo("""{"received":true,"counted":false}"""));
            Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }
}
