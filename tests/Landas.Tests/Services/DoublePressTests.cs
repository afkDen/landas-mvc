using Landas.Tests.Reports;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Hatid;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Services;

/// <summary>A button pressed twice sends two requests at the same moment. Both get an answer and the work is done once.</summary>
public class DoublePressTests : ReportDatabaseTest
{
    private static readonly DevicePlace Market = new("Market", "Ermita", "market", null, 14.5790, 120.9850);
    private static readonly DevicePlace Home = new("Bahay", "Ermita", "home", null, 14.5800, 120.9860);

    [Test, Repeat(3)]
    public async Task GrantingARoleTwice_LeavesOneGrant()
    {
        // Arrange
        var admin = await AddUserAsync();
        await Get<IRoleGrantService>().GrantAsync(null, admin.Id, StaffRole.Admin, null);
        var person = await AddUserAsync();

        // Act
        var answers = await PressTwiceAsync(s =>
            s.GetRequiredService<IRoleGrantService>().GrantAsync(admin.Id, person.Id, StaffRole.Moderator, Manila));

        // Assert
        Assert.That(answers.Count(a => a.Succeeded), Is.GreaterThanOrEqualTo(1));
        Assert.That(await Reload().RoleGrants.CountAsync(g => g.UserId == person.Id), Is.EqualTo(1));
    }

    [Test, Repeat(3)]
    public async Task FlaggingAPhotoTwice_CountsOnce()
    {
        // Arrange
        var photo = await AddPhotoAsync(await AddReportAsync((await AddWalkerAsync()).Id), PhotoStatus.Approved);
        var person = await AddWalkerAsync();

        // Act
        var answers = await PressTwiceAsync(s =>
            s.GetRequiredService<IReportPhotoService>().FlagAsync(person.Id, photo.Id, PhotoFlagReason.Person));

        // Assert
        Assert.That(answers.Select(a => a.Succeeded), Is.All.True);
        Assert.That(await Reload().PhotoFlags.CountAsync(f => f.PhotoId == photo.Id), Is.EqualTo(1));
    }

    [Test, Repeat(3)]
    public async Task StartingAShareTwice_MakesOneShare()
    {
        // Arrange
        var owner = (await AddUserAsync()).Id;
        var (id, key) = (SealedBox.RandomText(16), SealedBox.RandomText(32));
        var (route, name) = (SealedBox.Seal(key, id, "route", "{}"), SealedBox.Seal(key, id, "name", "Ana"));
        var request = new StartHatidRequest
        {
            Id = id,
            ArriveBy = App.Clock.GetUtcNow().AddHours(1).ToUnixTimeMilliseconds(),
            Route = new SealedRoute { Iv = route.Iv, Ct = route.Ct },
            Name = new SealedName { Iv = name.Iv, Ct = name.Ct }
        };

        // Act
        var answers = await PressTwiceAsync(s => s.GetRequiredService<IHatidService>().StartAsync(owner, request));

        // Assert
        Assert.That(answers.Count(a => a.Succeeded), Is.EqualTo(1));
        Assert.That(answers.Single(a => !a.Succeeded).Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(await Reload().HatidShares.CountAsync(s => s.Id == id), Is.EqualTo(1));
    }

    [TestCase(null)]
    [TestCase(PlaceShortcut.Home)]
    [Repeat(3)]
    public async Task SavingAPlaceTwice_MakesOnePlace(PlaceShortcut? shortcut)
    {
        // Arrange
        var person = await AddUserAsync();
        var input = new SavedPlaceInput("Market", null, null, 14.5790, 120.9850, null, shortcut, Guid.NewGuid());

        // Act
        var answers = await PressTwiceAsync(s => s.GetRequiredService<ISavedPlaceService>().CreateAsync(person.Id, input));

        // Assert
        var saved = await Reload().SavedPlaces.SingleAsync(p => p.UserId == person.Id);
        Assert.That(answers.Select(a => a.Succeeded), Is.All.True);
        Assert.That(answers.Select(a => a.Value), Is.All.EqualTo(saved.Id));
        Assert.That(saved.Shortcut, Is.EqualTo(shortcut));
    }

    [Test]
    public async Task SavingAnotherPlaceFromTheSameForm_KeepsBoth()
    {
        // Arrange: the Back button shows the old form with its old key.
        var person = await AddUserAsync();
        var first = new SavedPlaceInput("Market", null, null, 14.5790, 120.9850, null, null, Guid.NewGuid());
        await Get<ISavedPlaceService>().CreateAsync(person.Id, first);
        Reload();

        // Act
        var second = await Get<ISavedPlaceService>().CreateAsync(person.Id, first with { Name = "Church" });

        // Assert
        Assert.That(second.Succeeded, Is.True);
        var names = await Reload().SavedPlaces.Where(p => p.UserId == person.Id).Select(p => p.Name).ToListAsync();
        Assert.That(names, Is.EquivalentTo(new[] { "Market", "Church" }));
    }

    [Test, Repeat(3)]
    public async Task KeepingThePhonesPlacesTwice_AddsThemOnce()
    {
        // Arrange
        var person = await AddUserAsync();

        // Act
        var added = await PressTwiceAsync(s => s.GetRequiredService<ISavedPlaceService>().ImportAsync(person.Id, [Market], Home, null));

        // Assert
        Assert.That(added.Sum(), Is.EqualTo(2));
        Assert.That(await Reload().SavedPlaces.CountAsync(p => p.UserId == person.Id), Is.EqualTo(2));
    }

    [Test, Repeat(3)]
    public async Task KeepingThePhonesWalkingNeedsTwice_AddsThemOnce()
    {
        // Arrange
        var person = await AddUserAsync();
        DeviceNeeds[] sets = [new("custom:1", "Slow days", WalkingBase.CaneSenior, MissingDataChoice.Optimistic, new(500, null, null, true, 1))];

        // Act
        var added = await PressTwiceAsync(s => s.GetRequiredService<IWalkingProfileService>().ImportAsync(person.Id, sets, null));

        // Assert
        Assert.That(added.Sum(), Is.EqualTo(1));
        Assert.That(await Reload().WalkingProfiles.CountAsync(p => p.UserId == person.Id), Is.EqualTo(1));
    }

    private Task<T[]> PressTwiceAsync<T>(Func<IServiceProvider, Task<T>> work) =>
        Task.WhenAll(InItsOwnRequestAsync(work), InItsOwnRequestAsync(work));

    private async Task<T> InItsOwnRequestAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = App.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        return await work(scope.ServiceProvider);
    }
}
