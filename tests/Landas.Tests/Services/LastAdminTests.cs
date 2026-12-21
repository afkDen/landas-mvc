using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Services;

/// <summary>Two admins leave at the same moment. One of them has to stay.</summary>
public class LastAdminTests : DatabaseTest
{
    private readonly ApplicationUser[] _admins = new ApplicationUser[2];

    [SetUp]
    public async Task StartWithTwoAdminsAsync()
    {
        await Db.RoleGrants.ExecuteDeleteAsync();
        for (var i = 0; i < 2; i++)
        {
            _admins[i] = await AddUserAsync();
            await Get<IRoleGrantService>().GrantAsync(null, _admins[i].Id, StaffRole.Admin, null);
        }
    }

    [Test, Repeat(3)]
    public async Task Removing_each_other_leaves_one_admin()
    {
        // Arrange
        var grants = await Db.RoleGrants.AsNoTracking().ToDictionaryAsync(g => g.UserId, g => g.Id);

        // Act
        await Task.WhenAll(
            InItsOwnRequestAsync(s => s.GetRequiredService<IRoleGrantService>().RevokeAsync(_admins[0].Id, grants[_admins[1].Id])),
            InItsOwnRequestAsync(s => s.GetRequiredService<IRoleGrantService>().RevokeAsync(_admins[1].Id, grants[_admins[0].Id])));

        // Assert
        Assert.That(await Db.RoleGrants.CountAsync(g => g.Role == StaffRole.Admin), Is.EqualTo(1));
    }

    [Test, Repeat(3)]
    public async Task Deleting_both_accounts_leaves_one_admin()
    {
        // Arrange
        await Task.WhenAll(_admins.Select(admin =>
            InItsOwnRequestAsync(s => s.GetRequiredService<IAccountDataService>().DeleteAsync(admin.Id, Password))));

        // Act and assert
        Assert.That(await Db.RoleGrants.CountAsync(g => g.Role == StaffRole.Admin), Is.EqualTo(1));
    }

    private async Task InItsOwnRequestAsync(Func<IServiceProvider, Task> work)
    {
        await using var scope = App.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        await work(scope.ServiceProvider);
    }
}
