using System.Text;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Geo;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class AccountDataServiceTests : DatabaseTest
{
    private const string Manila = "1380600000";

    [SetUp]
    public void OpenRequest() =>
        Get<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = Services };

    [Test]
    public async Task Delete_keeps_shared_rows_without_the_name_and_removes_personal_ones()
    {
        // Arrange
        var user = await AddUserAsync();
        var neighbor = await AddUserAsync();
        await AddRowsForAsync(user, neighbor);

        // Act
        var result = await Get<IAccountDataService>().DeleteAsync(user.Id, Password);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var report = await Reload().Reports.Include(r => r.Votes).Include(r => r.Photo).Include(r => r.Repair!.Updates)
            .SingleAsync(r => r.StreetKey == user.UserName);
        Assert.That((report.ReporterId, report.Note), Is.EqualTo(((Guid?)null, (string?)null)));
        Assert.That(report.Photo, Is.Null);
        Assert.That(report.Votes.Single().UserId, Is.EqualTo(neighbor.Id), "a neighbor's vote is not touched");
        Assert.That(report.Repair!.OfficerId, Is.Null);
        Assert.That(report.Repair.Updates.Single().OfficerId, Is.Null);

        Assert.That(await Db.Users.AnyAsync(u => u.Id == user.Id), Is.False);
        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.UserId == user.Id), Is.False);
        Assert.That(await Db.WalkingProfiles.AnyAsync(p => p.UserId == user.Id), Is.False);
        Assert.That(await Db.HatidShares.AnyAsync(s => s.OwnerId == user.Id), Is.False);
        Assert.That(await Db.RecoveryCodes.AnyAsync(c => c.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task Delete_needs_the_password()
    {
        var user = await AddUserAsync();

        var result = await Get<IAccountDataService>().DeleteAsync(user.Id, "wrong password");

        Assert.That(result.FieldErrors, Contains.Key("Password"));
        Assert.That(await Reload().Users.AnyAsync(u => u.Id == user.Id), Is.True);
    }

    [Test]
    public async Task The_only_admin_cannot_delete_their_account()
    {
        // Arrange
        var admin = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, admin.Id, StaffRole.Admin, null);

        // Act
        var result = await Get<IAccountDataService>().DeleteAsync(admin.Id, Password);

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("account_error_last_admin"));
        Assert.That(await Reload().Users.AnyAsync(u => u.Id == admin.Id), Is.True);
    }

    [Test]
    public async Task Export_has_the_persons_rows_and_no_secrets()
    {
        // Arrange
        var user = await AddUserAsync();
        var neighbor = await AddUserAsync();
        await AddRowsForAsync(user, neighbor);
        var codeHash = await Db.RecoveryCodes.Where(c => c.UserId == user.Id).Select(c => c.CodeHash).FirstAsync();

        // Act
        var json = Encoding.UTF8.GetString(await Get<IAccountDataService>().ExportAsync(user.Id));

        // Assert
        Assert.That(json, Does.Contain("Bahay ni Lola Niña").And.Contain("My needs").And.Contain("cane_senior"));
        Assert.That(json, Does.Contain("near the gate"));
        Assert.That(json, Does.Not.Contain(neighbor.UserName).And.Not.Contain(neighbor.Id.ToString()));
        Assert.That(json, Does.Not.Contain(user.PasswordHash).And.Not.Contain(codeHash).And.Not.Contain("write-token"));
    }

    private async Task AddRowsForAsync(ApplicationUser user, ApplicationUser neighbor)
    {
        var now = App.Clock.GetUtcNow();
        await Get<IRecoveryCodeService>().ReplaceAsync(user.Id);
        Db.SavedPlaces.Add(new SavedPlace
        {
            UserId = user.Id, Name = "Bahay ni Lola Niña", Location = GeoShapes.Point(120.98, 14.58), CreatedAt = now, UpdatedAt = now
        });
        Db.WalkingProfiles.Add(new WalkingProfile
        {
            UserId = user.Id, Name = "My needs", Base = WalkingBase.CaneSenior, IsActive = true, CreatedAt = now, UpdatedAt = now
        });
        Db.UserSettings.Add(new UserSetting { UserId = user.Id, Theme = ThemeChoice.Dark, UpdatedAt = now });
        Db.HatidShares.Add(new HatidShare
        {
            Id = Guid.NewGuid().ToString("N")[..22], OwnerId = user.Id, WriteTokenHash = "write-token",
            CreatedAt = now, UpdatedAt = now, ExpiresAt = now.AddHours(1),
            Subscribers = [new HatidSubscriber { Endpoint = "https://push.example/1", CreatedAt = now }]
        });
        Db.Reports.Add(new Report
        {
            ReporterId = user.Id,
            KindCode = "no_curb_ramp",
            Tier = ProblemTier.Permanent,
            Status = ReportStatus.Verified,
            Location = GeoShapes.Point(120.98, 14.58),
            StreetKey = user.UserName,
            Note = "near the gate",
            CreatedAt = now,
            Votes = [new ReportVote { UserId = neighbor.Id, Kind = VoteKind.StillThere, Weight = 1, CreatedAt = now }],
            Photo = new ReportPhoto { Content = [1, 2, 3], ContentType = "image/jpeg", CreatedAt = now },
            Repair = new Repair
            {
                AreaCode = Manila, OfficerId = user.Id, CreatedAt = now, UpdatedAt = now,
                Updates = [new RepairUpdate { OfficerId = user.Id, CreatedAt = now }]
            }
        });
        await Db.SaveChangesAsync();
    }
}
