using System.Net;
using System.Text.RegularExpressions;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Staff;

/// <summary>The console and admin pages, used the way a browser uses them.</summary>
[TestFixture]
public partial class StaffPageTests : StaffDatabaseTest
{
    private static readonly string[] AreaPages = ["/console", "/console/barriers", "/console/evidence"];

    private static readonly string[] AdminPages =
        ["/admin", "/admin/roles", "/admin/roles/give", "/admin/areas", "/admin/areas/create", "/admin/areas/1380600000",
            "/admin/areas/1380600000/edit", "/admin/areas/1380600000/delete", "/admin/kinds", "/admin/kinds/create",
            "/admin/kinds/flooding", "/admin/kinds/flooding/edit", "/admin/kinds/flooding/delete", "/admin/log"];

    [Test]
    public async Task ConsolePages_open_for_the_officer_and_are_hidden_from_everyone_else()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        var free = await AddReportAsync();
        string[] pages =
        [
            .. AreaPages.Select(p => $"{p}?place={Manila}"), $"/console/barriers/{repair.ReportId}", $"/console/repairs/create/{free.Id}",
            $"/console/repairs/{repair.Id}/edit", $"/console/repairs/{repair.Id}/done", $"/console/repairs/{repair.Id}/delete"
        ];
        var own = await App.CreateBrowserForAsync(officer);
        var walker = await App.CreateBrowserForAsync(await AddUserAsync());
        var stranger = await App.CreateBrowserForAsync(await AddOfficerAsync(Makati));
        var signedOut = App.CreateBrowser();

        // Act and assert
        foreach (var page in pages)
        {
            Assert.That((await own.GetAsync(page)).StatusCode, Is.EqualTo(HttpStatusCode.OK), page);
            Assert.That((await signedOut.GetAsync(page)).Headers.Location?.ToString(), Does.Contain("/account/login"), page);
            Assert.That((await walker.GetAsync(page)).StatusCode, Is.Not.EqualTo(HttpStatusCode.OK), page);
            Assert.That((await stranger.GetAsync(page)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound), page);
        }
    }

    [Test]
    public async Task ConsoleForms_sent_by_a_wrong_area_officer_change_nothing()
    {
        // Arrange
        var repair = await AddPlanAsync(await AddOfficerAsync());
        var free = await AddReportAsync();
        var stranger = await App.CreateBrowserForAsync(await AddOfficerAsync(Makati));
        (string, string)[] fields =
        [
            ("ReportId", repair.ReportId.ToString()), ("RowVersion", Convert.ToBase64String(repair.RowVersion)), ("Note", "taken over"),
            ("place", Manila)
        ];
        string[] actions =
        [
            $"/console/repairs/create/{free.Id}", $"/console/repairs/{repair.Id}/edit", $"/console/repairs/{repair.Id}/done",
            $"/console/repairs/{repair.Id}/delete", "/console/evidence/csv", "/console/evidence/print"
        ];

        // Act and assert
        foreach (var action in actions)
        {
            var response = await stranger.PostFormAsync("/console/evidence", action, fields);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), action);
        }

        var stored = await StoredRepairAsync(repair.ReportId);
        Assert.That((stored.Status, stored.Note), Is.EqualTo((RepairStatus.Registered, "Order 7")));
        Assert.That(await Db.Repairs.AnyAsync(r => r.ReportId == free.Id), Is.False);
    }

    [Test]
    public async Task AdminPages_open_only_for_an_admin()
    {
        // Arrange
        var admin = await App.CreateBrowserForAsync(await AddAdminAsync());
        var officer = await App.CreateBrowserForAsync(await AddOfficerAsync());

        // Act and assert
        foreach (var page in AdminPages)
        {
            Assert.That((await admin.GetAsync(page)).StatusCode, Is.EqualTo(HttpStatusCode.OK), page);
            Assert.That((await officer.GetAsync(page)).StatusCode, Is.Not.EqualTo(HttpStatusCode.OK), page);
        }
    }

    [Test]
    public async Task Forms_without_a_token_are_refused()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddAdminAsync());

        // Act and assert
        foreach (var action in new[] { "/console/evidence/csv", "/admin/roles/give", "/admin/areas/create", "/admin/kinds/create" })
        {
            var response = await browser.PostAsync(action, new FormUrlEncodedContent([]));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), action);
        }
    }

    [Test]
    public async Task A_repair_is_planned_edited_and_marked_done_with_one_message_each_time()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddOfficerAsync());
        var report = await AddReportAsync();
        var create = $"/console/repairs/create/{report.Id}";

        // Act
        var planned = await browser.PostFormAsync(create, create, ("PlannedFor", Today.AddDays(5).ToString("yyyy-MM-dd")), ("Note", "Order 12"));
        var afterPlan = await FollowAsync(browser, planned);
        var repair = await StoredRepairAsync(report.Id);

        var edit = $"/console/repairs/{repair.Id}/edit";
        var edited = await browser.PostFormAsync(edit, edit,
            ("ReportId", report.Id.ToString()), ("RowVersion", await HiddenAsync(browser, edit, "RowVersion")), ("Note", "Order 13"));
        var afterEdit = await FollowAsync(browser, edited);

        var done = $"/console/repairs/{repair.Id}/done";
        var finished = await browser.PostFormAsync(done, done,
            ("reportId", report.Id.ToString()), ("rowVersion", await HiddenAsync(browser, done, "RowVersion")));
        var afterDone = await FollowAsync(browser, finished);

        // Assert
        Assert.That(planned.Headers.Location?.ToString(), Is.EqualTo($"/console/barriers/{report.Id}"));
        Assert.That(afterPlan, Does.Contain("Plan saved.").And.Contain("Order 12"));
        Assert.That(afterEdit, Does.Contain("Plan saved.").And.Contain("Order 13"));
        Assert.That(afterDone, Does.Contain("Walkers near it will be asked"));
        Assert.That((await StoredRepairAsync(report.Id)).Status, Is.EqualTo(RepairStatus.Done));
    }

    [Test]
    public async Task A_repair_plan_with_a_note_that_is_too_long_shows_the_form_again()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddOfficerAsync());
        var create = $"/console/repairs/create/{(await AddReportAsync()).Id}";

        // Act
        var response = await browser.PostFormAsync(create, create, ("Note", new string('x', 2000)));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("field-validation-error"));
    }

    [Test]
    public async Task Evidence_comes_as_a_csv_file_and_as_a_page_to_print()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var browser = await App.CreateBrowserForAsync(officer);
        await AddPlanAsync(officer);

        // Act
        var csv = await browser.PostFormAsync("/console/evidence", "/console/evidence/csv", ("place", Manila));
        var print = await browser.PostFormAsync("/console/evidence", "/console/evidence/print", ("place", Manila));

        // Assert
        Assert.That(csv.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/csv"));
        Assert.That(csv.Content.Headers.ContentDisposition?.FileName, Does.EndWith(".csv"));
        Assert.That(await csv.Content.ReadAsStringAsync(), Does.Contain("Order 7").And.Not.Contain("words of the reporter"));
        Assert.That(await FollowAsync(browser, print), Does.Contain("Walking barriers in Manila").And.Not.Contain("words of the reporter"));
    }

    [Test]
    public async Task A_role_is_given_and_removed_through_the_forms()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddAdminAsync());
        var person = await AddUserAsync();

        // Act
        var given = await browser.PostFormAsync("/admin/roles/give", "/admin/roles/give",
            ("UserName", person.UserName!), ("Role", "Officer"), ("Area", "Makati (1380300000)"));
        var grant = await Db.RoleGrants.SingleAsync(g => g.UserId == person.Id);
        var remove = $"/admin/roles/{grant.Id}/remove";
        var removed = await browser.PostFormAsync(remove, remove);

        // Assert
        Assert.That(given.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(grant.AreaCode, Is.EqualTo(Makati));
        Assert.That(await FollowAsync(browser, removed), Does.Contain("Role removed."));
        Assert.That(await Reload().RoleGrants.AnyAsync(g => g.UserId == person.Id), Is.False);
    }

    [Test]
    public async Task An_area_and_a_problem_kind_are_added_through_the_forms()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddAdminAsync());

        // Act
        var area = await browser.PostFormAsync("/admin/areas/create", "/admin/areas/create",
            ("Code", "1380600911"), ("Name", "Barangay 911"), ("Level", "Barangay"), ("Parent", "Manila"));
        var afterArea = await FollowAsync(browser, area);
        var kind = await browser.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            ("Code", "open_drain"), ("NameEn", "Open drain"), ("NameFil", "Bukas na kanal"), ("HintEn", "A drain with no cover."),
            ("HintFil", "Kanal na walang takip."), ("Icon", "report"), ("Tier", "Permanent"), ("SortOrder", "9"), ("IsActive", "true"));
        var afterKind = await FollowAsync(browser, kind);

        // Assert
        Assert.That(afterArea, Does.Contain("Area added.").And.Contain("Barangay 911"));
        Assert.That(afterKind, Does.Contain("Problem kind added.").And.Contain("Bukas na kanal"));
    }

    [Test]
    public async Task A_short_problem_without_hours_and_an_unknown_icon_are_refused()
    {
        // Arrange
        var browser = await App.CreateBrowserForAsync(await AddAdminAsync());

        // Act
        var response = await browser.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            ("Code", "short_kind"), ("NameEn", "Short"), ("NameFil", "Maikli"), ("HintEn", "Hint"), ("HintFil", "Paliwanag"),
            ("Icon", "not-an-icon"), ("Tier", "Temporary"), ("SortOrder", "9"));
        var html = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.That(html, Does.Contain("Say how many hours it stays on the map.").And.Contain("Choose one of the icons."));
        Assert.That(await Db.ProblemKinds.AnyAsync(k => k.Code == "short_kind"), Is.False);
    }

    [Test]
    public async Task The_page_you_shows_staff_tools_only_to_staff()
    {
        // Act
        var officer = await App.CreateBrowserForAsync(await AddOfficerAsync());
        var walker = await App.CreateBrowserForAsync(await AddUserAsync());

        // Assert
        Assert.That(await officer.GetStringAsync("/you"), Does.Contain("href=\"/console\"").And.Not.Contain("href=\"/admin\""));
        Assert.That(await walker.GetStringAsync("/you"), Does.Not.Contain("href=\"/console\""));
    }

    private static async Task<string> FollowAsync(HttpClient browser, HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        return WebUtility.HtmlDecode(await browser.GetStringAsync(response.Headers.Location));
    }

    /// <summary>The value of a hidden field, as the page wrote it.</summary>
    private static async Task<string> HiddenAsync(HttpClient browser, string page, string name)
    {
        var html = await browser.GetStringAsync(page);
        var field = InputTag().Matches(html).Select(m => m.Value).Single(i => i.Contains($"name=\"{name}\"", StringComparison.OrdinalIgnoreCase));
        return WebUtility.HtmlDecode(ValueAttribute().Match(field).Groups[1].Value);
    }

    [GeneratedRegex("<input[^>]*>")]
    private static partial Regex InputTag();

    [GeneratedRegex("value=\"([^\"]*)\"")]
    private static partial Regex ValueAttribute();
}
