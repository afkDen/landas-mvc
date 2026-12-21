using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Admin;

namespace Landas.Tests.Staff;

[TestFixture]
public class AdminServiceTests : StaffDatabaseTest
{
    private static AreaForm Area(string code, string name = "Bagong Lugar", string? parent = null) =>
        new() { Code = code, Name = name, Level = AreaLevel.Barangay, Parent = parent };

    private static ProblemKindForm Kind(string code) => new()
    {
        Code = code, NameEn = "Low branch", NameFil = "Mababang sanga", HintEn = "A branch at head height.",
        HintFil = "Sangang kasintaas ng ulo.", Icon = "report", Tier = ProblemTier.Temporary, LifespanHours = 24, SortOrder = 50
    };

    [TestCase("Manila", Manila)]
    [TestCase(" manila ", Manila)]
    [TestCase("Makati (1380300000)", Makati)]
    [TestCase("1380300000", Makati)]
    [TestCase("Mani", null)]
    [TestCase("9999999999", null)]
    [TestCase("", null)]
    public async Task An_area_field_accepts_a_name_or_a_number_from_the_list(string typed, string? code)
    {
        // Act and assert
        Assert.That(await Get<IAreaService>().FindCodeAsync(typed), Is.EqualTo(code));
    }

    [Test]
    public async Task Giving_a_role_finds_the_account_and_the_area()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var person = await AddUserAsync();

        // Act
        var result = await Get<IStaffService>().GiveAsync(admin.Id, person.UserName!.ToUpperInvariant(), StaffRole.Officer, "Manila");

        // Assert
        Assert.That(result.Succeeded, Is.True);
        var row = (await Get<IStaffService>().ListAsync(person.UserName, null, 1, 20)).Items.Single();
        Assert.That((row.Role, row.AreaName), Is.EqualTo((StaffRole.Officer, "Manila")));
    }

    [Test]
    public async Task Giving_a_role_says_which_field_is_wrong()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var person = await AddUserAsync();
        var staff = Get<IStaffService>();

        // Act
        var noAccount = await staff.GiveAsync(admin.Id, "nobody_here", StaffRole.Officer, "Manila");
        var noArea = await staff.GiveAsync(admin.Id, person.UserName!, StaffRole.Officer, "Nowhere");

        // Assert
        Assert.That(noAccount.FieldErrors.Keys.Single(), Is.EqualTo(nameof(GiveRoleForm.UserName)));
        Assert.That(noArea.FieldErrors.Keys.Single(), Is.EqualTo(nameof(GiveRoleForm.Area)));
    }

    [TestCase(StaffRole.Officer, false)]
    [TestCase(StaffRole.Moderator, false)]
    [TestCase(StaffRole.Organizer, true)]
    public async Task A_barangay_is_too_small_for_roles_that_work_with_reports(StaffRole role, bool allowed)
    {
        // Arrange
        var admin = await AddAdminAsync();
        var person = await AddUserAsync();
        var code = Random.Shared.NextInt64(2_000_000_000, 9_000_000_000).ToString();
        await Get<IAreaService>().CreateAsync(admin.Id, Area(code));

        // Act
        var result = await Get<IStaffService>().GiveAsync(admin.Id, person.UserName!, role, code);

        // Assert
        Assert.That(result.Succeeded, Is.EqualTo(allowed));
        Assert.That(result.FieldErrors.Keys, Is.EqualTo(allowed ? [] : new[] { nameof(GiveRoleForm.Area) }));
    }

    [Test]
    public async Task Someone_who_is_not_an_admin_cannot_change_anything()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var person = await AddUserAsync();
        var kind = (await Get<IProblemKindService>().GetFormAsync("flooding"))!;
        var area = (await Get<IAreaService>().GetFormAsync(Makati))!;

        // Act
        ServiceResult[] results =
        [
            await Get<IStaffService>().GiveAsync(officer.Id, person.UserName!, StaffRole.Admin, null),
            await Get<IAreaService>().CreateAsync(officer.Id, Area("1380600901")),
            await Get<IAreaService>().EditAsync(officer.Id, Makati, area),
            await Get<IAreaService>().DeleteAsync(officer.Id, Makati, area.RowVersion),
            await Get<IProblemKindService>().CreateAsync(officer.Id, Kind("low_branch_x")),
            await Get<IProblemKindService>().EditAsync(officer.Id, "flooding", kind),
            await Get<IProblemKindService>().RemoveAsync(officer.Id, "flooding", kind.RowVersion)
        ];

        // Assert
        Assert.That(results.Select(r => r.Error), Has.All.EqualTo(ServiceError.Forbidden));
    }

    [Test]
    public async Task An_area_can_be_added_edited_and_deleted_but_not_from_an_old_page()
    {
        // Arrange
        const string code = "1380600902";
        var admin = await AddAdminAsync();
        var areas = Get<IAreaService>();

        // Act
        var added = await areas.CreateAsync(admin.Id, Area(code, parent: "Manila"));
        var form = (await areas.GetFormAsync(code))!;
        var parent = form.Parent;
        form.Name = "Barangay 902";
        var edited = await areas.EditAsync(admin.Id, code, form);
        var fromOldPage = await areas.DeleteAsync(admin.Id, code, form.RowVersion);
        var deleted = await areas.DeleteAsync(admin.Id, code, (await areas.GetFormAsync(code))!.RowVersion);

        // Assert
        Assert.That(parent, Is.EqualTo("Manila (1380600000)"));
        Assert.That(
            new[] { added, edited, fromOldPage, deleted }.Select(r => r.MessageKey),
            Is.EqualTo(new[] { "admin_area_added", "admin_area_saved", "admin_error_changed", "admin_area_deleted" }));
        Assert.That(await areas.FindAsync(code), Is.Null);
    }

    [Test]
    public async Task An_area_needs_a_free_number_and_a_parent_that_is_not_inside_it()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var city = await AddAreaAsync();
        var barangay = await AddAreaAsync(city);
        var form = (await Get<IAreaService>().GetFormAsync(city))!;
        form.Parent = barangay;

        // Act
        var taken = await Get<IAreaService>().CreateAsync(admin.Id, Area(Manila));
        var circle = await Get<IAreaService>().EditAsync(admin.Id, city, form);

        // Assert
        Assert.That(taken.FieldErrors.Keys.Single(), Is.EqualTo(nameof(AreaForm.Code)));
        Assert.That(circle.FieldErrors.Keys.Single(), Is.EqualTo(nameof(AreaForm.Parent)));
    }

    [Test]
    public async Task An_area_in_use_cannot_be_deleted()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var city = await AddAreaAsync();
        await AddOfficerAsync(city);
        var form = (await Get<IAreaService>().GetFormAsync(city))!;

        // Act
        var result = await Get<IAreaService>().DeleteAsync(admin.Id, city, form.RowVersion);

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("admin_area_error_used"));
    }

    [Test]
    public async Task A_kind_no_report_uses_is_deleted_and_a_kind_in_use_is_switched_off()
    {
        // Arrange
        var admin = await AddAdminAsync();
        var kinds = Get<IProblemKindService>();
        await kinds.CreateAsync(admin.Id, Kind("low_branch"));
        await kinds.CreateAsync(admin.Id, Kind("low_sign"));
        await AddReportAsync(kind: "low_sign");

        // Act
        var unused = await kinds.RemoveAsync(admin.Id, "low_branch", (await kinds.GetFormAsync("low_branch"))!.RowVersion);
        var used = await kinds.RemoveAsync(admin.Id, "low_sign", (await kinds.GetFormAsync("low_sign"))!.RowVersion);

        // Assert
        Assert.That((unused.MessageKey, used.MessageKey), Is.EqualTo(("admin_kind_deleted", "admin_kind_switched_off")));
        Assert.That(await kinds.FindAsync("low_branch"), Is.Null);
        Assert.That((await kinds.FindAsync("low_sign"))!.Kind.IsActive, Is.False);
        Assert.That(await WasLoggedAsync(admin.Id, "kind.switch_off"), Is.True);
    }

    [Test]
    public async Task A_kind_in_use_keeps_how_long_it_lasts()
    {
        // Arrange
        var admin = await AddAdminAsync();
        await AddReportAsync();
        var form = (await Get<IProblemKindService>().GetFormAsync("broken_surface"))!;
        (form.Tier, form.LifespanHours) = (ProblemTier.Temporary, 5);

        // Act
        var result = await Get<IProblemKindService>().EditAsync(admin.Id, "broken_surface", form);

        // Assert
        Assert.That(result.FieldErrors.Keys.Single(), Is.EqualTo(nameof(ProblemKindForm.Tier)));
    }

    [Test]
    public async Task The_log_names_people_and_areas_newest_first_and_pages()
    {
        // Arrange
        var admin = await AddAdminAsync();
        await Get<IAreaService>().CreateAsync(admin.Id, Area("1380600903", "Barangay 903"));
        await Get<IProblemKindService>().CreateAsync(admin.Id, Kind("low_wire"));

        // Act
        var history = Get<IActivityHistory>();
        var first = await history.ListAsync(null, admin.UserName, 1, 1);
        var second = await history.ListAsync(null, admin.UserName, 2, 1);
        var areasOnly = await history.ListAsync("area", admin.UserName, 1, 20);

        // Assert
        Assert.That(first.Total, Is.EqualTo(2));
        Assert.That((first.Items[0].Action, first.Items[0].About), Is.EqualTo(("kind.create", "Low branch")));
        Assert.That((second.Items[0].Action, second.Items[0].About), Is.EqualTo(("area.create", "Barangay 903")));
        Assert.That(areasOnly.Items.Single().Who, Is.EqualTo(admin.UserName));
    }

    [Test]
    public async Task The_log_keeps_a_line_when_the_account_is_gone()
    {
        // Arrange
        Db.ActivityLogs.Add(new ActivityLog
        {
            ActorId = Guid.NewGuid(), Role = StaffRole.Officer, Action = "repair.gone", At = App.Clock.GetUtcNow()
        });
        await Db.SaveChangesAsync();

        // Act
        var row = (await Get<IActivityHistory>().ListAsync("repair", null, 1, 50)).Items.Single(r => r.Action == "repair.gone");

        // Assert
        Assert.That(AdminWords.ActorKey(row), Is.EqualTo("admin_log_account_gone"));
    }
}
