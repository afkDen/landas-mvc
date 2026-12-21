using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Walkers;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class WalkingProfileServiceTests : DatabaseTest
{
    private IWalkingProfileService Needs => Get<IWalkingProfileService>();

    private static WalkingProfileInput Set(string name, WalkingBase walkingBase = WalkingBase.Wheelchair, WalkingLimits? limits = null) =>
        new(name, walkingBase, MissingDataChoice.Optimistic, limits ?? WalkingStandards.For(walkingBase).Limits);

    [Test]
    public async Task Create_saves_the_set_and_puts_it_in_use()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Needs.CreateAsync(user.Id, Set("  Mama  ", limits: new(60, 100, 25, false, 0.8)));

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        var row = await Reload().WalkingProfiles.SingleAsync(p => p.Id == result.Value);
        Assert.That((row.UserId, row.Name, row.IsActive), Is.EqualTo((user.Id, "Mama", true)));
        Assert.That((row.MaxInclinePermille, row.MinWidthCm, row.MaxKerbMm, row.StairsAllowed, row.SpeedMps), Is.EqualTo((60, 100, 25, false, 0.8)));
    }

    [Test]
    public async Task Only_one_set_is_in_use_at_a_time()
    {
        // Arrange
        var user = await AddUserAsync();
        var first = (await Needs.CreateAsync(user.Id, Set("Morning"))).Value;
        var second = (await Needs.CreateAsync(user.Id, Set("Evening"))).Value;

        // Act
        await Needs.UseAsync(user.Id, first);

        // Assert
        var active = await Reload().WalkingProfiles.Where(p => p.UserId == user.Id && p.IsActive).Select(p => p.Id).ToListAsync();
        Assert.That(active, Is.EqualTo(new[] { first }));
        Assert.That(await Db.WalkingProfiles.AnyAsync(p => p.Id == second && p.IsActive), Is.False);
    }

    [TestCase("Standard")]
    [TestCase("wheelchair and stroller")]
    [TestCase("LIGTAS (NIGHT WALKING)")]
    public async Task A_name_of_a_ready_made_set_is_refused(string name)
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Needs.CreateAsync(user.Id, Set(name));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("needs_duplicate"));
        Assert.That(result.FieldErrors, Contains.Key("Name"));
    }

    [Test]
    public async Task A_name_already_used_is_refused_in_any_letter_case_but_not_for_another_person()
    {
        // Arrange
        var user = await AddUserAsync();
        var other = await AddUserAsync();
        await Needs.CreateAsync(user.Id, Set("Rainy days"));

        // Act
        var again = await Needs.CreateAsync(user.Id, Set("RAINY DAYS"));
        var otherPerson = await Needs.CreateAsync(other.Id, Set("Rainy days"));

        // Assert
        Assert.That(again.MessageKey, Is.EqualTo("needs_duplicate"));
        Assert.That(otherPerson.Succeeded, Is.True);
    }

    [Test]
    public async Task A_name_over_32_characters_or_empty_is_refused()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var tooLong = await Needs.CreateAsync(user.Id, Set(new string('a', 33)));
        var empty = await Needs.CreateAsync(user.Id, Set("  "));

        // Assert
        Assert.That(tooLong.MessageKey, Is.EqualTo("needs_error_name_long"));
        Assert.That(empty.FieldErrors, Contains.Key("Name"));
    }

    [TestCase(-1, 90, 19, 1.0, "RiseCm")]
    [TestCase(1001, 90, 19, 1.0, "RiseCm")]
    [TestCase(83, 0, 19, 1.0, "WidthCm")]
    [TestCase(83, 1001, 19, 1.0, "WidthCm")]
    [TestCase(83, 90, -5, 1.0, "KerbCm")]
    [TestCase(83, 90, 19, 0.0, "SpeedMps")]
    [TestCase(83, 90, 19, 10.5, "SpeedMps")]
    public async Task A_limit_the_map_cannot_use_is_refused_on_its_field(int rise, int width, int kerb, double speed, string field)
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Needs.CreateAsync(user.Id, Set("Out of range", limits: new(rise, width, kerb, true, speed)));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That(result.FieldErrors, Contains.Key(field));
    }

    [Test]
    public async Task A_blank_limit_means_no_limit()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Needs.CreateAsync(user.Id, Set("No limits", limits: new(null, null, null, true, 1.2)));

        // Assert
        var row = await Reload().WalkingProfiles.SingleAsync(p => p.Id == result.Value);
        Assert.That((row.MaxInclinePermille, row.MinWidthCm, row.MaxKerbMm), Is.EqualTo(((int?)null, (int?)null, (int?)null)));
    }

    [Test]
    public async Task A_person_may_keep_ten_sets_and_no_more()
    {
        // Arrange
        var user = await AddUserAsync();
        for (var i = 0; i < IWalkingProfileService.MaxProfiles; i++)
        {
            Assert.That((await Needs.CreateAsync(user.Id, Set($"Set {i}"))).Succeeded, Is.True);
        }

        // Act
        var result = await Needs.CreateAsync(user.Id, Set("Set eleven"));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("needs_error_too_many"));
    }

    [Test]
    public async Task Another_person_cannot_read_use_change_or_delete_a_set()
    {
        // Arrange
        var owner = await AddUserAsync();
        var stranger = await AddUserAsync();
        var id = (await Needs.CreateAsync(owner.Id, Set("Private"))).Value;
        var version = (await Needs.GetAsync(owner.Id, id)).Value.RowVersion;

        // Act
        var results = new[]
        {
            (await Needs.GetAsync(stranger.Id, id)).Error,
            (await Needs.UseAsync(stranger.Id, id)).Error,
            (await Needs.UpdateAsync(stranger.Id, id, Set("Taken"), version)).Error,
            (await Needs.DeleteAsync(stranger.Id, id, version)).Error
        };

        // Assert
        Assert.That(results, Is.All.EqualTo(ServiceError.NotFound));
        Assert.That((await Reload().WalkingProfiles.SingleAsync(p => p.Id == id)).Name, Is.EqualTo("Private"));
    }

    [Test]
    public async Task Update_with_an_old_row_version_says_it_was_changed_elsewhere()
    {
        // Arrange
        var user = await AddUserAsync();
        var id = (await Needs.CreateAsync(user.Id, Set("Before"))).Value;
        var oldVersion = (await Needs.GetAsync(user.Id, id)).Value.RowVersion;
        await Needs.UpdateAsync(user.Id, id, Set("Middle"), oldVersion);

        // Act
        var result = await Needs.UpdateAsync(user.Id, id, Set("After"), oldVersion);

        // Assert
        Assert.That((result.Error, result.MessageKey), Is.EqualTo((ServiceError.Conflict, "needs_error_changed")));
        Assert.That((await Reload().WalkingProfiles.SingleAsync(p => p.Id == id)).Name, Is.EqualTo("Middle"));
    }

    [Test]
    public async Task Choosing_a_ready_made_set_switches_off_the_own_set_but_keeps_it()
    {
        // Arrange
        var user = await AddUserAsync();
        var id = (await Needs.CreateAsync(user.Id, Set("Mine"))).Value;

        // Act
        var result = await Needs.UseReadyMadeAsync(user.Id, WalkingBase.BlindLowVision);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        var overview = await Needs.GetOverviewAsync(user.Id);
        Assert.That((overview.Base, overview.Active), Is.EqualTo((WalkingBase.BlindLowVision, (WalkingProfileItem?)null)));
        Assert.That(overview.Own.Single().Id, Is.EqualTo(id));
    }

    [Test]
    public async Task A_made_up_ready_made_set_is_refused()
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Needs.UseReadyMadeAsync(user.Id, (WalkingBase)99);

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(await Db.UserSettings.AnyAsync(s => s.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task Deleting_the_set_in_use_puts_the_standard_needs_back()
    {
        // Arrange
        var user = await AddUserAsync();
        await Needs.UseReadyMadeAsync(user.Id, WalkingBase.Wheelchair);
        var id = (await Needs.CreateAsync(user.Id, Set("In use"))).Value;
        var version = (await Needs.GetAsync(user.Id, id)).Value.RowVersion;

        // Act
        var result = await Needs.DeleteAsync(user.Id, id, version);

        // Assert
        Assert.That(result.Succeeded, Is.True);
        var overview = await Needs.GetOverviewAsync(user.Id);
        Assert.That((overview.Base, overview.Active, overview.Own.Count), Is.EqualTo((WalkingBase.Standard, (WalkingProfileItem?)null, 0)));
    }

    [Test]
    public async Task The_map_gets_the_set_in_use_in_the_shape_it_reads()
    {
        // Arrange
        var user = await AddUserAsync();
        var id = (await Needs.CreateAsync(user.Id, new WalkingProfileInput(
            "Mama", WalkingBase.CaneSenior, MissingDataChoice.Cautious, new(null, 80, 30, true, 0.9)))).Value;

        // Act
        var active = await Needs.GetForMapAsync(user.Id);

        // Assert
        var json = JsonSerializer.Serialize(active, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.That(json, Is.EqualTo(
            "{\"base\":\"cane_senior\",\"own\":{\"id\":\"custom:" + id + "\",\"name\":\"Mama\",\"base\":\"cane_senior\","
            + "\"missingData\":\"cautious\",\"limits\":{\"maxInclinePermille\":null,\"minWidthCm\":80,\"maxKerbMm\":30,"
            + "\"stairsAllowed\":true,\"speedMps\":0.9}}}"));
    }

    [Test]
    public async Task The_map_gets_the_ready_made_set_when_no_own_set_is_in_use()
    {
        // Arrange
        var user = await AddUserAsync();
        await Needs.UseReadyMadeAsync(user.Id, WalkingBase.LigtasNight);

        // Act
        var active = await Needs.GetForMapAsync(user.Id);

        // Assert
        Assert.That((active.Base, active.Own), Is.EqualTo(("ligtas_night", (MapNeeds?)null)));
    }

    [Test]
    public async Task Importing_from_a_phone_skips_names_in_use_and_keeps_the_set_that_was_in_use()
    {
        // Arrange
        var user = await AddUserAsync();
        await Needs.CreateAsync(user.Id, Set("Already"));
        await Needs.UseReadyMadeAsync(user.Id, WalkingBase.Standard);
        var phone = new List<DeviceNeeds>
        {
            new("custom:1", "Already", WalkingBase.Wheelchair, MissingDataChoice.Optimistic, WalkingStandards.For(WalkingBase.Wheelchair).Limits),
            new("custom:2", "From phone", WalkingBase.CaneSenior, MissingDataChoice.Cautious, new(50, null, null, true, 0.9)),
            new("custom:3", "Broken", WalkingBase.Wheelchair, MissingDataChoice.Optimistic, new(2000, null, null, true, 1))
        };

        // Act
        var added = await Needs.ImportAsync(user.Id, phone, "custom:2");

        // Assert
        Assert.That(added, Is.EqualTo(1));
        var overview = await Needs.GetOverviewAsync(user.Id);
        Assert.That(overview.Active?.Name, Is.EqualTo("From phone"));
        Assert.That(overview.Own.Select(p => p.Name), Is.EquivalentTo(new[] { "Already", "From phone" }));
    }

    [Test]
    public void The_ready_made_sets_have_the_limits_the_map_plans_with()
    {
        // Act
        var wheelchair = WalkingStandards.For(WalkingBase.Wheelchair).Limits;

        // Assert
        Assert.That(wheelchair, Is.EqualTo(new WalkingLimits(83, 90, 19, false, 1.0)));
        Assert.That(WalkingStandards.All.Where(b => b != WalkingBase.Wheelchair).Select(b => WalkingStandards.For(b).Limits),
            Is.All.Matches<WalkingLimits>(l => l is not null && l.MaxInclinePermille is null && l.MinWidthCm is null && l.MaxKerbMm is null && l.StairsAllowed));
        Assert.That(WalkingStandards.All.Select(WalkingStandards.WireName),
            Is.EqualTo(new[] { "standard", "wheelchair", "cane_senior", "blind_low_vision", "ligtas_night" }));
    }
}
