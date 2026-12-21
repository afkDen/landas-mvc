using System.Net;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>What an admin does with roles, areas and kinds of problem, and who may open the staff pages at all.</summary>
[TestFixture]
public class AdminJourneyTests : JourneyTest
{
    [Test]
    public async Task An_admin_gives_and_removes_roles_and_keeps_areas_and_problem_kinds_and_every_change_is_logged()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var person = await AddWalkerAsync();
        var walker = await AddWalkerAsync();
        using var boss = await App.CreateBrowserForAsync(admin);
        using var plain = await App.CreateBrowserForAsync(walker);

        // Act: wrong role forms.
        using var noOne = await boss.PostFormAsync("/admin/roles/give", "/admin/roles/give",
            ("UserName", "nobody_here"), ("Role", "Officer"), ("Area", "Makati (1380300000)"));
        using var noArea = await boss.PostFormAsync("/admin/roles/give", "/admin/roles/give", ("UserName", person.UserName!), ("Role", "Officer"));
        using var noRole = await boss.PostFormAsync("/admin/roles/give", "/admin/roles/give", ("UserName", person.UserName!), ("Area", "Makati (1380300000)"));
        using var byWalker = await plain.PostFormAsync("/account/manage", "/admin/roles/give",
            ("UserName", person.UserName!), ("Role", "Admin"));

        // Assert
        Assert.That(new[] { noOne, noArea, noRole }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(byWalker.Headers.Location?.ToString(), Does.Contain("/error/403"));
        Assert.That(await Db.RoleGrants.AnyAsync(g => g.UserId == person.Id), Is.False);
        Assert.That(await Db.RoleGrants.AnyAsync(g => g.UserId == walker.Id), Is.False);

        // Act: give a role, then see the person use it.
        using var given = await boss.PostFormAsync("/admin/roles/give", "/admin/roles/give",
            ("UserName", person.UserName!), ("Role", "Officer"), ("Area", "Makati (1380300000)"));
        var grant = await Db.RoleGrants.SingleAsync(g => g.UserId == person.Id);
        using var signedIn = await App.SignInAsync(person.UserName!, Password);
        using var console = await signedIn.GetAsync($"/console?place={Makati}");
        using var otherCity = await signedIn.GetAsync($"/console?place={Manila}");
        using var adminPage = await signedIn.GetAsync("/admin");

        // Assert
        Assert.That(await FollowAsync(boss, given), Does.Contain("Role given").Or.Contain(person.UserName!));
        Assert.That((grant.Role, grant.AreaCode, grant.GrantedById), Is.EqualTo((StaffRole.Officer, Makati, admin.Id)));
        Assert.That(console.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(otherCity.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "only their own area");
        Assert.That(adminPage.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));

        // Act: take it away again; the open session loses it at once.
        var remove = $"/admin/roles/{grant.Id}/remove";
        Assert.That(await boss.GetStringAsync(remove), Does.Contain(person.UserName!));
        using var removed = await boss.PostFormAsync(remove, remove);
        var afterRemove = await FollowAsync(boss, removed);
        using var afterRemoval = await signedIn.GetAsync($"/console?place={Makati}");
        using var lastAdmin = await boss.PostFormAsync("/admin/roles/give", $"/admin/roles/{(await Db.RoleGrants.SingleAsync(g => g.UserId == admin.Id)).Id}/remove");

        // Assert
        Assert.That(afterRemove, Does.Contain("Role removed."));
        Assert.That(await Reload().RoleGrants.AnyAsync(g => g.UserId == person.Id), Is.False);
        Assert.That(afterRemoval.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.RoleGrants.AnyAsync(g => g.UserId == admin.Id), Is.True, "the last admin stays");
        Assert.That(lastAdmin.Headers.Location!.ToString(), Is.EqualTo("/admin/roles"));

        // Act: areas, with bad forms first.
        (string, string)[] area = [("Code", "1380600911"), ("Name", "Barangay 911"), ("Level", "Barangay"), ("Parent", "Manila (1380600000)")];
        using var shortCode = await boss.PostFormAsync("/admin/areas/create", "/admin/areas/create", ("Code", "12"), ("Name", "Tiny"), ("Level", "City"));
        using var taken = await boss.PostFormAsync("/admin/areas/create", "/admin/areas/create", ("Code", Manila), ("Name", "Copy"), ("Level", "City"));
        using var noParent = await boss.PostFormAsync("/admin/areas/create", "/admin/areas/create", [.. area.Where(f => f.Item1 != "Parent"), ("Parent", "Atlantis")]);
        using var createdArea = await boss.PostFormAsync("/admin/areas/create", "/admin/areas/create", area);
        var areaPage = await FollowAsync(boss, createdArea);
        using var edited = await boss.PostFormAsync("/admin/areas/1380600911/edit", "/admin/areas/1380600911/edit",
            ("Code", "1380600911"), ("Name", "Barangay 911 Malate"), ("Level", "Barangay"), ("Parent", "Manila (1380600000)"),
            ("RowVersion", await HiddenAsync(boss, "/admin/areas/1380600911/edit", "RowVersion")));

        // Assert
        Assert.That(new[] { shortCode, taken, noParent }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(areaPage, Does.Contain("Area added.").And.Contain("Barangay 911"));
        Assert.That(await FollowAsync(boss, edited), Does.Contain("Barangay 911 Malate"));
        Assert.That(await Db.Areas.CountAsync(a => a.Code == Manila), Is.EqualTo(1));

        // Act: an area in use cannot go; an unused one can.
        using var inUse = await boss.PostFormAsync($"/admin/areas/{Makati}/delete", $"/admin/areas/{Makati}/delete",
            ("RowVersion", await HiddenAsync(boss, $"/admin/areas/{Makati}/delete", "RowVersion")));
        using var unused = await boss.PostFormAsync("/admin/areas/1380600911/delete", "/admin/areas/1380600911/delete",
            ("RowVersion", await HiddenAsync(boss, "/admin/areas/1380600911/delete", "RowVersion")));

        // Assert
        Assert.That(inUse.Headers.Location!.ToString(), Is.EqualTo($"/admin/areas/{Makati}"));
        Assert.That(await Db.Areas.AnyAsync(a => a.Code == Makati), Is.True);
        Assert.That(unused.Headers.Location!.ToString(), Is.EqualTo("/admin/areas"));
        Assert.That(await Reload().Areas.AnyAsync(a => a.Code == "1380600911"), Is.False);

        // Act: problem kinds, with bad forms first.
        (string, string)[] kind =
        [
            ("Code", "open_drain"), ("NameEn", "Open drain"), ("NameFil", "Bukas na kanal"), ("HintEn", "A drain with no cover."),
            ("HintFil", "Kanal na walang takip."), ("Icon", "report"), ("Tier", "Permanent"), ("SortOrder", "90"), ("IsActive", "true")
        ];
        using var noHours = await boss.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            [.. kind.Where(f => f.Item1 is not "Tier" and not "Code"), ("Code", "short_kind"), ("Tier", "Temporary")]);
        using var badIcon = await boss.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            [.. kind.Where(f => f.Item1 is not "Icon" and not "Code"), ("Code", "odd_kind"), ("Icon", "not-an-icon")]);
        using var badCode = await boss.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            [.. kind.Where(f => f.Item1 != "Code"), ("Code", "Bad Code")]);
        using var createdKind = await boss.PostFormAsync("/admin/kinds/create", "/admin/kinds/create", kind);
        using var spare = await boss.PostFormAsync("/admin/kinds/create", "/admin/kinds/create",
            [.. kind.Where(f => f.Item1 != "Code"), ("Code", "spare_kind")]);
        var kindPage = await FollowAsync(boss, createdKind);
        using var kindEdited = await boss.PostFormAsync("/admin/kinds/open_drain/edit", "/admin/kinds/open_drain/edit",
            [.. kind.Where(f => f.Item1 != "NameEn"), ("NameEn", "Uncovered drain"), ("RowVersion", await HiddenAsync(boss, "/admin/kinds/open_drain/edit", "RowVersion"))]);

        // Assert
        Assert.That(new[] { noHours, badIcon, badCode }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.ProblemKinds.AnyAsync(k => k.Code == "short_kind" || k.Code == "odd_kind" || k.Code == "Bad Code"), Is.False);
        Assert.That(kindPage, Does.Contain("Problem kind added.").And.Contain("Bukas na kanal"));
        Assert.That(await FollowAsync(boss, kindEdited), Does.Contain("Uncovered drain"));
        Assert.That((await plain.GetAsync("/admin/kinds")).StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));

        // Act: a kind that walkers used is only switched off; one nobody used is deleted.
        var reporter = await App.CreateBrowserForAsync(person);
        using var reported = await reporter.PostFormAsync("/reports/create", "/reports/create", ReportFields("open_drain", NewSpot(), "no cover"));
        using var switchOff = await boss.PostFormAsync("/admin/kinds/open_drain/delete", "/admin/kinds/open_drain/delete",
            ("RowVersion", await HiddenAsync(boss, "/admin/kinds/open_drain/delete", "RowVersion")));
        using var gone = await boss.PostFormAsync("/admin/kinds/spare_kind/delete", "/admin/kinds/spare_kind/delete",
            ("RowVersion", await HiddenAsync(boss, "/admin/kinds/spare_kind/delete", "RowVersion")));

        // Assert
        Assert.That(reported.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().ProblemKinds.SingleAsync(k => k.Code == "open_drain")).IsActive, Is.False, "old reports keep their kind");
        Assert.That(await Db.ProblemKinds.AnyAsync(k => k.Code == "spare_kind"), Is.False);
        using var oldReport = await reporter.PostFormAsync("/reports/create", "/reports/create", ReportFields("open_drain", NewSpot()));
        Assert.That(oldReport.StatusCode, Is.EqualTo(HttpStatusCode.OK), "nobody can report a switched off kind");

        // Act: read the log.
        var log = await boss.GetAsync("/admin/log");
        var filtered = await boss.GetAsync("/admin/log?subject=area");
        using var walkerLog = await plain.GetAsync("/admin/log");
        var actions = await Db.ActivityLogs.Where(a => a.ActorId == admin.Id).Select(a => a.Action).ToListAsync();

        // Assert
        Assert.That(log.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(filtered.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(walkerLog.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
        Assert.That(actions, Is.EquivalentTo(new[]
        {
            "role.grant", "role.revoke", "area.create", "area.edit", "area.delete",
            "kind.create", "kind.create", "kind.edit", "kind.switch_off", "kind.delete"
        }));
        Assert.That(await Db.ActivityLogs.Where(a => a.ActorId == admin.Id).AllAsync(a => a.Role == StaffRole.Admin && a.Target != null));
    }
}

/// <summary>Every staff page, for every kind of person: who gets in and who is turned away.</summary>
[TestFixture]
public class StaffAccessJourneyTests : JourneyTest
{
    private static readonly string[] Pages =
        ["/console", "/moderation", "/mapathons/create", "/mapathons/settle", "/venues", "/venues/buildings/create", "/admin"];

    private static readonly Dictionary<string, StaffRole[]> Allowed = new()
    {
        ["/console"] = [StaffRole.Officer, StaffRole.Admin],
        ["/moderation"] = [StaffRole.Moderator, StaffRole.Admin],
        ["/mapathons/create"] = [StaffRole.Organizer, StaffRole.Admin],
        ["/mapathons/settle"] = [StaffRole.Moderator, StaffRole.Admin],
        ["/venues"] = [StaffRole.VenueManager, StaffRole.Admin],
        ["/venues/buildings/create"] = [StaffRole.Admin],
        ["/admin"] = [StaffRole.Admin]
    };

    public static IEnumerable<TestCaseData> EveryRoleAndPage()
    {
        foreach (var role in new StaffRole?[] { null, StaffRole.Officer, StaffRole.Moderator, StaffRole.Organizer, StaffRole.VenueManager, StaffRole.Admin })
        {
            foreach (var page in Pages)
            {
                var opens = role is { } r && Allowed[page].Contains(r);
                yield return new TestCaseData(role, page, opens).SetName($"{role?.ToString() ?? "Walker"}_{(opens ? "opens" : "is_refused_at")}_{page}");
            }
        }
    }

    [TestCaseSource(nameof(EveryRoleAndPage))]
    public async Task A_page_opens_for_the_roles_it_is_for_and_turns_everyone_else_away(StaffRole? role, string page, bool opens)
    {
        // Arrange
        var person = role is null ? await AddWalkerAsync() : await AddStaffAsync(role.Value, role == StaffRole.Admin ? null : Manila);
        using var browser = await App.CreateBrowserForAsync(person);
        using var signedOut = App.CreateBrowser();

        // Act
        using var answer = await browser.GetAsync(page);
        using var stranger = await signedOut.GetAsync(page);

        // Assert
        if (opens)
        {
            Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        else
        {
            Assert.That(answer.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
            Assert.That(answer.Headers.Location?.ToString(), Does.Contain("/error/403"));
        }

        Assert.That(stranger.Headers.Location!.ToString(), Does.Contain("/account/login"), "signed out people are asked to sign in");
    }
}
