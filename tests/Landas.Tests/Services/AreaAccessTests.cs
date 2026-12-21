using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class AreaAccessTests : DatabaseTest
{
    private const string MetroManila = "1300000000";
    private const string Manila = "1380600000";
    private const string Makati = "1380300000";
    private const string CebuCity = "0730600000";

    [Test]
    public async Task An_officer_acts_only_in_their_own_city()
    {
        // Arrange
        var officer = await AddStaffAsync(StaffRole.Officer, Manila);
        var access = Get<IAreaAccess>();

        // Assert
        Assert.That(await access.CanActAsync(officer.Id, StaffRole.Officer, Manila), Is.True);
        Assert.That(await access.CanActAsync(officer.Id, StaffRole.Officer, Makati), Is.False);
        Assert.That(await access.CanActAsync(officer.Id, StaffRole.Officer, MetroManila), Is.False, "the area above is not theirs");
        Assert.That(await access.CanActAsync(officer.Id, StaffRole.Officer, null), Is.False);
        Assert.That(await access.CanActAsync(officer.Id, StaffRole.Moderator, Manila), Is.False, "another role");
    }

    [Test]
    public async Task A_role_in_a_region_covers_its_cities()
    {
        // Arrange
        var moderator = await AddStaffAsync(StaffRole.Moderator, MetroManila);

        // Act
        var scope = await Get<IAreaAccess>().GetScopeAsync(moderator.Id, StaffRole.Moderator);

        // Assert
        Assert.That(scope.Covers(Manila) && scope.Covers(Makati), Is.True);
        Assert.That(scope.Covers(CebuCity), Is.False);
    }

    [Test]
    public async Task An_admin_acts_everywhere_and_a_walker_nowhere()
    {
        // Arrange
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var walker = await AddUserAsync();
        var access = Get<IAreaAccess>();

        // Assert
        Assert.That(await access.CanActAsync(admin.Id, StaffRole.Officer, CebuCity), Is.True);
        Assert.That((await access.GetScopeAsync(walker.Id, StaffRole.Officer)).IsEmpty, Is.True);
    }

    [Test]
    public async Task Only_an_admin_can_give_a_role()
    {
        // Arrange
        var officer = await AddStaffAsync(StaffRole.Officer, Manila);
        var walker = await AddUserAsync();

        // Act
        var result = await Get<IRoleGrantService>().GrantAsync(officer.Id, walker.Id, StaffRole.Officer, Manila);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
        Assert.That(await Db.RoleGrants.AnyAsync(g => g.UserId == walker.Id), Is.False);
    }

    [Test]
    public async Task A_role_needs_an_area_that_exists()
    {
        // Arrange
        var walker = await AddUserAsync();

        // Act
        var result = await Get<IRoleGrantService>().GrantAsync(null, walker.Id, StaffRole.Officer, "0000000000");

        // Assert
        Assert.That(result.FieldErrors, Contains.Key("AreaCode"));
    }

    [Test]
    public async Task Removing_the_last_grant_removes_the_role_and_records_it()
    {
        // Arrange
        var admin = await AddStaffAsync(StaffRole.Admin, null);
        var officer = await AddStaffAsync(StaffRole.Officer, Manila);
        var grants = Get<IRoleGrantService>();
        await grants.GrantAsync(admin.Id, officer.Id, StaffRole.Officer, Makati);
        var ids = await Db.RoleGrants.Where(g => g.UserId == officer.Id).Select(g => g.Id).ToListAsync();
        var users = Get<UserManager<ApplicationUser>>();

        // Act and assert: one area left keeps the role, none left removes it.
        await grants.RevokeAsync(admin.Id, ids[0]);
        Assert.That(await users.IsInRoleAsync(officer, nameof(StaffRole.Officer)), Is.True);
        await grants.RevokeAsync(admin.Id, ids[1]);
        Assert.That(await users.IsInRoleAsync(officer, nameof(StaffRole.Officer)), Is.False);
        Assert.That(
            await Db.ActivityLogs.CountAsync(a => a.Action == "role.revoke" && a.Target == $"user:{officer.Id}"), Is.EqualTo(2));
    }

    private async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        var result = await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        Assert.That(result.Succeeded, Is.True);
        return user;
    }
}
