using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Console;
using Landas.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Staff;

[TestFixture]
public class RepairServiceTests : StaffDatabaseTest
{
    private IRepairService Repairs => Get<IRepairService>();

    [Test]
    public async Task Create_SavesThePlan_ItsFirstStep_AndALogLine()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var report = await AddReportAsync();

        // Act
        var result = await Repairs.CreateAsync(officer.Id, report.Id, new RepairForm { PlannedFor = Today.AddDays(3), Note = " Order 7 " });

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("console_plan_saved"));
        var repair = await StoredRepairAsync(report.Id);
        Assert.That((repair.Status, repair.Note, repair.AreaCode), Is.EqualTo((RepairStatus.Scheduled, "Order 7", Manila)));
        Assert.That(repair.Updates.Single().OfficerId, Is.EqualTo(officer.Id));
        Assert.That(await WasLoggedAsync(officer.Id, "repair.plan"), Is.True);
    }

    [Test]
    public async Task Create_WithADateThatPassed_SaysSoBesideTheField()
    {
        var officer = await AddOfficerAsync();
        var report = await AddReportAsync();

        var result = await Repairs.CreateAsync(officer.Id, report.Id, new RepairForm { PlannedFor = Today.AddDays(-1) });

        Assert.That(result.FieldErrors.Keys, Is.EqualTo(new[] { nameof(RepairForm.PlannedFor) }));
        Assert.That(await Db.Repairs.AnyAsync(r => r.ReportId == report.Id), Is.False);
    }

    [TestCase(ReportStatus.Pending, "broken_surface")]
    [TestCase(ReportStatus.Rejected, "broken_surface")]
    [TestCase(ReportStatus.Open, "flooding")]
    public async Task Create_NeedsAConfirmedLastingProblem(ReportStatus status, string kind)
    {
        var officer = await AddOfficerAsync();
        var report = await AddReportAsync(status: status, kind: kind);

        var result = await Repairs.CreateAsync(officer.Id, report.Id, new RepairForm());

        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
    }

    [Test]
    public async Task Create_ForABarrierSomeonePlannedAlready_IsAConflict()
    {
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);

        var result = await Repairs.CreateAsync(officer.Id, repair.ReportId, new RepairForm());

        Assert.That(result.MessageKey, Is.EqualTo("console_error_changed"));
    }

    [Test]
    public async Task Edit_AfterAnotherOfficerSaved_KeepsTheirChange()
    {
        // Arrange: both open the form, the first one saves
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        var first = await Repairs.EditAsync(officer.Id, repair.Id, new RepairForm { Note = "first", RowVersion = repair.RowVersion });
        Reload();

        // Act
        var second = await Repairs.EditAsync(officer.Id, repair.Id, new RepairForm { Note = "second", RowVersion = repair.RowVersion });

        // Assert
        Assert.That(first.Succeeded, Is.True);
        Assert.That(second.MessageKey, Is.EqualTo("console_error_changed"));
        Assert.That((await StoredRepairAsync(repair.ReportId)).Note, Is.EqualTo("first"));
    }

    [Test]
    public async Task Edit_MayKeepAPlannedDateThatHasPassed()
    {
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer, plannedFor: Today);
        var passed = Today.AddDays(-9);
        await Db.Repairs.Where(r => r.Id == repair.Id).ExecuteUpdateAsync(r => r.SetProperty(x => x.PlannedFor, passed));
        var form = (await Repairs.GetFormAsync(officer.Id, repair.Id)).Value;
        form.Note = "still waiting";

        var result = await Repairs.EditAsync(officer.Id, repair.Id, form);

        Assert.That(result.Succeeded, Is.True);
    }

    [Test]
    public async Task MarkDone_AsksWalkers_AndTellsTheReporter_ButIsNotFixedYet()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var walker = await AddUserAsync();
        var repair = await AddPlanAsync(officer);
        await Db.Reports.Where(r => r.Id == repair.ReportId).ExecuteUpdateAsync(r => r.SetProperty(x => x.ReporterId, walker.Id));

        // Act
        var result = await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("console_done_saved"));
        var stored = await StoredRepairAsync(repair.ReportId);
        Assert.That((stored.Status, stored.Report!.Status), Is.EqualTo((RepairStatus.Done, ReportStatus.Pending)));
        Assert.That(stored.Report.HasUnseenUpdate, Is.True);
        Assert.That((await Get<IBarrierService>().FindAsync(officer.Id, repair.ReportId))!.Barrier.Stage, Is.EqualTo(BarrierStage.Checking));
    }

    [Test]
    public async Task WhileWalkersCheck_NothingAboutThePlanCanChange()
    {
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);
        var version = (await StoredRepairAsync(repair.ReportId)).RowVersion;

        Assert.That((await Repairs.EditAsync(officer.Id, repair.Id, new RepairForm { RowVersion = version })).Succeeded, Is.False);
        Assert.That((await Repairs.MarkDoneAsync(officer.Id, repair.Id, version)).Succeeded, Is.False);
        Assert.That((await Repairs.DeleteAsync(officer.Id, repair.Id, version)).Succeeded, Is.False);
    }

    [Test]
    public async Task WhenWalkersSayItIsGone_TheConsoleShowsFixed_WithTheirAnswerLast()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);

        // Act
        await AnswerAsync(repair, VoteKind.Cleared, people: 2);

        // Assert
        var details = (await Get<IBarrierService>().FindAsync(officer.Id, repair.ReportId))!;
        Assert.That(details.Barrier.Stage, Is.EqualTo(BarrierStage.Fixed));
        Assert.That(details.Steps.Select(s => s.Status), Is.EqualTo(new RepairStatus?[] { RepairStatus.Registered, RepairStatus.Done, RepairStatus.Resolved }));
    }

    [Test]
    public async Task OneAnswer_IsNotEnoughToCallItFixed()
    {
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);

        await AnswerAsync(repair, VoteKind.Cleared, people: 1);

        Assert.That((await Get<IBarrierService>().FindAsync(officer.Id, repair.ReportId))!.Barrier.Stage, Is.EqualTo(BarrierStage.Checking));
    }

    [Test]
    public async Task WhenWalkersSayItIsStillThere_TheOfficeSeesTheirAnswer_AndCanWorkOnItAgain_ButNotDeleteIt()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);

        // Act
        await AnswerAsync(repair, VoteKind.StillThere, people: 2);

        // Assert
        var details = (await Get<IBarrierService>().FindAsync(officer.Id, repair.ReportId))!;
        Assert.That(details.Barrier.Stage, Is.EqualTo(BarrierStage.StillThere));
        Assert.That(ConsoleWords.StepKey(details.Steps[^1]), Is.EqualTo("console_stage_still_there"));

        var version = (await StoredRepairAsync(repair.ReportId)).RowVersion;
        var deleted = await Repairs.DeleteAsync(officer.Id, repair.Id, version);
        var edited = await Repairs.EditAsync(officer.Id, repair.Id, new RepairForm { Note = "again", RowVersion = version });
        Assert.That(deleted.MessageKey, Is.EqualTo("console_error_started"));
        Assert.That(edited.Succeeded, Is.True);
    }

    [Test]
    public async Task WhileWalkersCheck_AModeratorCannotAnswerForThem()
    {
        var officer = await AddOfficerAsync();
        var moderator = await AddStaffAsync(StaffRole.Moderator, Manila);
        var repair = await AddPlanAsync(officer);
        await Repairs.MarkDoneAsync(officer.Id, repair.Id, repair.RowVersion);
        Reload();

        var result = await Get<IModerationService>().ApproveReportAsync(moderator.Id, repair.ReportId);

        Assert.That(result.Error, Is.EqualTo(ServiceError.Conflict));
    }

    /// <summary>People at the spot answer, a minute after the work was called done.</summary>
    private async Task AnswerAsync(Repair repair, VoteKind answer, int people)
    {
        App.Clock.Advance(TimeSpan.FromMinutes(1));
        for (var i = 0; i < people; i++)
        {
            var walker = await AddUserAsync();
            (walker.Trust, walker.CreatedAt) = (10, App.Clock.GetUtcNow().AddDays(-30));
            await Db.SaveChangesAsync();
            Reload();
            var spot = repair.Report!.Location;
            var result = await Get<IReportVoteService>().CastAsync(walker.Id, repair.ReportId, answer, spot.Y, spot.X);
            Assert.That(result.Value, Is.EqualTo(VoteEligibility.Counted));
        }

        Reload();
    }

    [Test]
    public async Task Delete_RemovesAPlanThatNeverStarted()
    {
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);

        var result = await Repairs.DeleteAsync(officer.Id, repair.Id, repair.RowVersion);

        Assert.That(result.Succeeded, Is.True);
        Assert.That(await Reload().Repairs.AnyAsync(r => r.Id == repair.Id), Is.False);
        Assert.That((await Get<IBarrierService>().FindAsync(officer.Id, repair.ReportId))!.Barrier.Stage, Is.EqualTo(BarrierStage.NeedsPlan));
    }

    [Test]
    public async Task AnOfficerOfAnotherCity_CannotReadOrChangeAnything()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var repair = await AddPlanAsync(officer);
        var free = await AddReportAsync();
        var stranger = await AddOfficerAsync(Makati);

        // Act
        ServiceError?[] errors =
        [
            (await Repairs.CreateAsync(stranger.Id, free.Id, new RepairForm())).Error,
            (await Repairs.GetFormAsync(stranger.Id, repair.Id)).Error,
            (await Repairs.EditAsync(stranger.Id, repair.Id, new RepairForm { RowVersion = repair.RowVersion })).Error,
            (await Repairs.MarkDoneAsync(stranger.Id, repair.Id, repair.RowVersion)).Error,
            (await Repairs.DeleteAsync(stranger.Id, repair.Id, repair.RowVersion)).Error
        ];

        // Assert
        Assert.That(errors, Has.All.EqualTo(ServiceError.NotFound));
        Assert.That(await Get<IBarrierService>().FindAsync(stranger.Id, repair.ReportId), Is.Null);
        Assert.That((await StoredRepairAsync(repair.ReportId)).Status, Is.EqualTo(RepairStatus.Registered));
    }
}
