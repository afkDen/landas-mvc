using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Mapathons;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Mapathons;

public class StreetCheckServiceTests : MapathonTest
{
    private async Task<(ApplicationUser Organizer, Guid MapathonId, Guid TaskId)> StartAsync()
    {
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var mapathonId = await AddMapathonAsync(organizer, streets: 1);
        return (organizer, mapathonId, await TaskIdAsync(mapathonId));
    }

    private async Task<StreetTaskStatus> StatusAsync(Guid taskId) => (await Reload().StreetTasks.SingleAsync(t => t.Id == taskId)).Status;

    [Test]
    public async Task One_check_waits_for_a_second_person()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();

        // Act
        var result = await CheckAsync(walker, taskId);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.One));
        var saved = await Db.StreetChecks.SingleAsync(c => c.StreetTaskId == taskId);
        Assert.That(saved.UserId, Is.EqualTo(walker.Id));
        Assert.That(saved.Kind, Is.EqualTo(StreetCheckKind.Check));
        Assert.That(saved.Answers, Has.Count.EqualTo(7));
    }

    [Test]
    public async Task Two_people_who_agree_finish_the_street()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();

        // Act
        await CheckAsync(await AddUserAsync(), taskId);
        await CheckAsync(await AddUserAsync(), taskId);

        // Assert
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Agreed));
    }

    [Test]
    public async Task Not_sure_is_never_a_disagreement()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();

        // Act
        await CheckAsync(await AddUserAsync(), taskId, Answers(("sidewalk", "both")));
        await CheckAsync(await AddUserAsync(), taskId, Answers(("sidewalk", "unsure")));

        // Assert
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Agreed));
    }

    [Test]
    public async Task Two_people_who_differ_send_the_street_to_a_moderator()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();

        // Act
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "lit")));
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "dark")));

        // Assert
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Disputed));
    }

    [Test]
    public async Task A_third_person_is_told_two_people_already_checked_it()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        await CheckAsync(await AddUserAsync(), taskId);
        await CheckAsync(await AddUserAsync(), taskId);

        // Act
        var third = await CheckAsync(await AddUserAsync(), taskId);

        // Assert
        Assert.That(third.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(third.MessageKey, Is.EqualTo("community_audit_closed"));
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId), Is.EqualTo(2));
    }

    [Test]
    public async Task The_same_person_cannot_check_a_street_twice()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        await CheckAsync(walker, taskId);

        // Act
        var again = await CheckAsync(walker, taskId, Answers(("lighting", "dark")));

        // Assert
        Assert.That(again.MessageKey, Is.EqualTo("community_audit_already"));
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId), Is.EqualTo(1));
    }

    [Test]
    public async Task Sending_the_same_answers_twice_stores_them_once()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        var key = Guid.NewGuid();

        // Act
        var first = await Checks.SubmitAsync(walker.Id, taskId, key, Answers());
        var again = await Checks.SubmitAsync(walker.Id, taskId, key, Answers());

        // Assert
        Assert.That(first.Succeeded && again.Succeeded, Is.True);
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId), Is.EqualTo(1));
    }

    [Test]
    public async Task Answers_that_are_incomplete_or_unknown_are_refused()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        var missing = Answers();
        missing.Remove("ramps");

        // Act
        var incomplete = await CheckAsync(walker, taskId, missing);
        var unknown = await CheckAsync(walker, taskId, Answers(("surface", "slippery")));

        // Assert
        Assert.That(incomplete.Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That(unknown.Error, Is.EqualTo(ServiceError.Invalid));
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId), Is.Zero);
    }

    [Test]
    public async Task A_street_that_does_not_exist_says_so()
    {
        // Arrange
        var walker = await AddUserAsync();

        // Act
        var result = await CheckAsync(walker, Guid.NewGuid());

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task An_ended_mapathon_takes_no_more_answers()
    {
        // Arrange
        var (organizer, mapathonId, taskId) = await StartAsync();
        await Mapathons.CloseAsync(organizer.Id, mapathonId, (await Mapathons.GetAsync(mapathonId, organizer.Id))!.RowVersion);

        // Act
        var result = await CheckAsync(await AddUserAsync(), taskId);

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("community_mapathon_ended"));
        Assert.That(await Db.StreetChecks.AnyAsync(c => c.StreetTaskId == taskId), Is.False);
    }

    [Test]
    public async Task A_mapathon_ends_when_its_last_day_has_passed()
    {
        // Act and assert
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        App.Clock.Advance(TimeSpan.FromDays(15));
        try
        {
            var result = await CheckAsync(walker, taskId);

            Assert.That(result.MessageKey, Is.EqualTo("community_mapathon_ended"));
        }
        finally
        {
            App.Clock.Advance(TimeSpan.FromDays(-15));
        }
    }

    [Test]
    public async Task The_street_page_knows_if_it_is_open_full_or_done_by_this_person()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        await CheckAsync(walker, taskId);

        // Act
        var mine = await Checks.GetStreetAsync(taskId, walker.Id);
        var stranger = await Checks.GetStreetAsync(taskId, null);
        await CheckAsync(await AddUserAsync(), taskId);
        var full = await Checks.GetStreetAsync(taskId, null);

        // Assert
        Assert.That(mine!.CheckedByMe && mine.IsOpen && !mine.IsFull, Is.True);
        Assert.That(stranger!.CheckedByMe, Is.False);
        Assert.That(full!.IsFull, Is.True);
        Assert.That(await Checks.GetStreetAsync(Guid.NewGuid(), null), Is.Null);
    }

    [Test]
    public async Task A_person_can_read_back_only_their_own_answers()
    {
        // Arrange
        var (_, _, taskId) = await StartAsync();
        var walker = await AddUserAsync();
        await CheckAsync(walker, taskId, Answers(("lighting", "dark")));

        // Act
        var mine = await Checks.GetMyAnswersAsync(taskId, walker.Id);
        var other = await Checks.GetMyAnswersAsync(taskId, (await AddUserAsync()).Id);

        // Assert
        Assert.That(mine!["lighting"], Is.EqualTo("dark"));
        Assert.That(other, Is.Null);
    }

    private async Task<(Guid TaskId, ApplicationUser Moderator)> DisputeAsync()
    {
        var (_, _, taskId) = await StartAsync();
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "lit"), ("sidewalk", "both")));
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "dark"), ("sidewalk", "none")));
        return (taskId, await AddStaffAsync(StaffRole.Moderator, Malate));
    }

    [Test]
    public async Task A_moderator_sees_the_answers_that_differ_without_any_names()
    {
        // Arrange
        var (taskId, moderator) = await DisputeAsync();

        // Act
        var street = await Checks.GetDisputedAsync(moderator.Id, taskId);

        // Assert
        Assert.That(street.Succeeded, Is.True, street.MessageKey);
        Assert.That(street.Value.Conflicts.Select(c => (c.Question, c.First, c.Second)), Is.EqualTo(new[]
        {
            ("sidewalk", "both", "none"), ("lighting", "lit", "dark")
        }));
        Assert.That(street.Value.GetType().GetProperties().Select(p => p.Name), Has.None.Contain("User"));
    }

    [Test]
    public async Task A_moderator_settles_it_and_it_is_recorded()
    {
        // Arrange
        var (taskId, moderator) = await DisputeAsync();
        var picks = new Dictionary<string, string> { ["sidewalk"] = "none", ["lighting"] = "unsure" };

        // Act
        var result = await Checks.SettleAsync(moderator.Id, taskId, picks);

        // Assert
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Resolved));
        var decision = await Db.StreetChecks.SingleAsync(c => c.StreetTaskId == taskId && c.Kind == StreetCheckKind.Decision);
        Assert.That(decision.UserId, Is.EqualTo(moderator.Id));
        Assert.That(decision.Answers, Is.EquivalentTo(picks));
        Assert.That(await Db.ActivityLogs.AnyAsync(a => a.Action == "mapathon.settle" && a.Target == $"street:{taskId}" && a.ActorId == moderator.Id), Is.True);
    }

    [Test]
    public async Task A_moderator_of_another_area_or_a_walker_cannot_settle_or_see_it()
    {
        // Arrange
        var (taskId, _) = await DisputeAsync();
        var elsewhere = await AddStaffAsync(StaffRole.Moderator, Cebu);
        var walker = await AddUserAsync();
        var picks = new Dictionary<string, string> { ["sidewalk"] = "none", ["lighting"] = "lit" };

        // Act
        foreach (var person in new[] { elsewhere, walker })
        {
            Assert.That((await Checks.SettleAsync(person.Id, taskId, picks)).Error, Is.EqualTo(ServiceError.Forbidden));
            Assert.That((await Checks.GetDisputedAsync(person.Id, taskId)).Error, Is.EqualTo(ServiceError.Forbidden));
            Assert.That((await Checks.ListDisputedAsync(person.Id, 1)).Items.Any(s => s.TaskId == taskId), Is.False);
        }

        // Assert
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Disputed));
    }

    [Test]
    public async Task A_moderator_cannot_settle_a_street_they_checked_themselves()
    {
        // Arrange
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);
        var (_, _, taskId) = await StartAsync();
        await CheckAsync(moderator, taskId, Answers(("lighting", "lit")));
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "dark")));

        // Act
        var result = await Checks.SettleAsync(moderator.Id, taskId, new Dictionary<string, string> { ["lighting"] = "lit" });
        var list = await Checks.ListDisputedAsync(moderator.Id, 1);

        // Assert
        Assert.That((result.Error, result.MessageKey), Is.EqualTo((ServiceError.Forbidden, "community_settle_own")));
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Disputed));
        Assert.That(list.Items.Any(s => s.TaskId == taskId), Is.False);
    }

    [Test]
    public async Task An_organizer_is_not_a_moderator_even_for_their_own_mapathon()
    {
        // Arrange
        var (_, mapathonId, taskId) = await StartAsync();
        var organizer = (await Db.Mapathons.SingleAsync(m => m.Id == mapathonId)).OrganizerId!.Value;
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "lit")));
        await CheckAsync(await AddUserAsync(), taskId, Answers(("lighting", "dark")));

        // Act
        var result = await Checks.SettleAsync(organizer, taskId, new Dictionary<string, string> { ["lighting"] = "lit" });

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.Forbidden));
    }

    [Test]
    public async Task A_decision_must_answer_every_disagreement_with_an_answer_somebody_gave()
    {
        // Arrange
        var (taskId, moderator) = await DisputeAsync();

        // Act
        var tooFew = await Checks.SettleAsync(moderator.Id, taskId, new Dictionary<string, string> { ["sidewalk"] = "none" });
        var invented = await Checks.SettleAsync(moderator.Id, taskId, new Dictionary<string, string> { ["sidewalk"] = "one_side", ["lighting"] = "lit" });
        var extra = await Checks.SettleAsync(moderator.Id, taskId, new Dictionary<string, string> { ["sidewalk"] = "none", ["lighting"] = "lit", ["surface"] = "rough" });

        // Assert
        Assert.That(new[] { tooFew, invented, extra }.Select(r => r.MessageKey), Is.All.EqualTo("community_settle_pick_all"));
        Assert.That(await StatusAsync(taskId), Is.EqualTo(StreetTaskStatus.Disputed));
    }

    [Test]
    public async Task A_street_that_is_not_disputed_or_already_settled_cannot_be_settled()
    {
        // Arrange
        var (taskId, moderator) = await DisputeAsync();
        var picks = new Dictionary<string, string> { ["sidewalk"] = "none", ["lighting"] = "lit" };
        await Checks.SettleAsync(moderator.Id, taskId, picks);
        var (_, _, agreedTask) = await StartAsync();
        await CheckAsync(await AddUserAsync(), agreedTask);
        await CheckAsync(await AddUserAsync(), agreedTask);

        // Act
        var twice = await Checks.SettleAsync(moderator.Id, taskId, picks);
        var agreed = await Checks.SettleAsync(moderator.Id, agreedTask, picks);

        // Assert
        Assert.That(twice.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(agreed.Error, Is.EqualTo(ServiceError.Conflict));
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId && c.Kind == StreetCheckKind.Decision), Is.EqualTo(1));
    }

    [Test]
    public async Task The_list_to_settle_holds_only_disputed_streets_of_the_moderators_areas()
    {
        // Arrange
        var (taskId, moderator) = await DisputeAsync();
        var (_, _, openTask) = await StartAsync();
        var cityModerator = await AddStaffAsync(StaffRole.Moderator, Manila);
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        // Act
        var own = await Checks.ListDisputedAsync(moderator.Id, 1);
        var city = await Checks.ListDisputedAsync(cityModerator.Id, 1);
        var all = await Checks.ListDisputedAsync(admin.Id, 1);
        var nobody = await Checks.ListDisputedAsync((await AddUserAsync()).Id, 1);

        // Assert
        Assert.That(own.Items.Select(s => s.TaskId), Does.Contain(taskId).And.Not.Contain(openTask));
        Assert.That(city.Items.Select(s => s.TaskId), Does.Contain(taskId));
        Assert.That(all.Items.Select(s => s.TaskId), Does.Contain(taskId));
        Assert.That(nobody.Items, Is.Empty);
    }
}
