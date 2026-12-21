using Landas.Web.Models.Entities;
using Landas.Web.Services.Console;

namespace Landas.Tests.Staff;

/// <summary>What an officer sees: areas, counts, lists, busy areas and evidence.</summary>
[TestFixture]
public class ConsoleReadTests : StaffDatabaseTest
{
    [Test]
    public async Task AnOfficer_SeesTheirArea_TheAreasInside_AndNoOther()
    {
        // Arrange
        var region = await AddAreaAsync();
        var city = await AddAreaAsync(region);
        var barangay = await AddAreaAsync(city);
        var officer = await AddOfficerAsync(city);
        var areas = Get<IConsoleAreas>();

        // Act
        var list = await areas.ListAsync(officer.Id);

        // Assert
        Assert.That(list.Select(a => a.Code), Is.EquivalentTo(new[] { city, barangay }));
        Assert.That((await areas.FindAsync(officer.Id, city))!.Codes, Is.EquivalentTo(new[] { city, barangay }));
        Assert.That(await areas.FindAsync(officer.Id, region), Is.Null);
        Assert.That(await areas.FindAsync(officer.Id, Makati), Is.Null);
    }

    [Test]
    public async Task WithoutAChoice_TheAreaWithTheMostBarriersOpens()
    {
        var city = await AddAreaAsync();
        var barangay = await AddAreaAsync(city);
        await AddReportAsync(barangay);
        var officer = await AddOfficerAsync(city);

        Assert.That((await Get<IConsoleAreas>().FindAsync(officer.Id, null))!.Code, Is.EqualTo(barangay));
    }

    [Test]
    public async Task Barriers_AreCountedAndFiltered_WithoutTheReportersWords()
    {
        // Arrange
        var city = await AddAreaAsync();
        var officer = await AddOfficerAsync(city);
        await AddReportAsync(city);
        await AddReportAsync(city, kind: "no_curb_ramp");
        await AddReportAsync(city, status: ReportStatus.Pending);
        await AddReportAsync(city, status: ReportStatus.Open, kind: "flooding");
        await AddPlanAsync(officer, city);
        var area = (await Get<IConsoleAreas>().FindAsync(officer.Id, city))!;
        var barriers = Get<IBarrierService>();

        // Act
        var counts = await barriers.CountAsync(area);
        var ramps = await barriers.ListAsync(area, BarrierGroup.NeedsPlan, "no_curb_ramp", 1, 20);
        var all = await barriers.ListAsync(area, null, null, 1, 2);

        // Assert
        Assert.That(
            (counts[BarrierGroup.NeedsPlan], counts[BarrierGroup.Planned], counts[BarrierGroup.Checking], counts[BarrierGroup.Fixed]),
            Is.EqualTo((2, 1, 0, 0)));
        Assert.That(ramps.Items.Single().Kind.Code, Is.EqualTo("no_curb_ramp"));
        Assert.That((all.Items.Count, all.Total), Is.EqualTo((2, 3)));
        Assert.That(all.Items.Select(b => b.Note), Has.None.EqualTo("words of the reporter"));
    }

    [Test]
    public async Task ARepairFixedLongAgo_LeavesTheConsole()
    {
        var city = await AddAreaAsync();
        var officer = await AddOfficerAsync(city);
        var repair = await AddPlanAsync(officer, city);
        var report = (await Db.Reports.FindAsync(repair.ReportId))!;
        (report.Status, report.ClosedAt) = (ReportStatus.Cleared, App.Clock.GetUtcNow().AddDays(-RepairRules.FixedShownDays - 1));
        await Db.SaveChangesAsync();
        var area = (await Get<IConsoleAreas>().FindAsync(officer.Id, city))!;

        Assert.That((await Get<IBarrierService>().CountAsync(area))[BarrierGroup.Fixed], Is.Zero);
    }

    [Test]
    public async Task BusyAreas_LeaveOutToday_RejectedReports_AndDistrustedPeople()
    {
        // Arrange: four people who count, then rows that must not
        var city = await AddAreaAsync();
        var officer = await AddOfficerAsync(city);
        for (var i = 0; i < 4; i++)
        {
            await AddReportAsync(city, ReportStatus.Open, "flooding", (await AddUserAsync()).Id);
        }

        await AddReportAsync(city, ReportStatus.Open, "flooding", (await AddUserAsync()).Id, daysAgo: 0);
        await AddReportAsync(city, ReportStatus.Rejected, "flooding", (await AddUserAsync()).Id);
        var distrusted = await AddUserAsync();
        distrusted.Trust = -5;
        await AddReportAsync(city, ReportStatus.Open, "flooding", distrusted.Id);
        var area = (await Get<IConsoleAreas>().FindAsync(officer.Id, city))!;
        var before = await Get<IBusyAreaService>().FindAsync(area, null);

        // Act
        await AddReportAsync(city, ReportStatus.Open, "flooding", (await AddUserAsync()).Id);
        var after = await Get<IBusyAreaService>().FindAsync(area, null);
        var otherKind = await Get<IBusyAreaService>().FindAsync(area, "light_out");

        // Assert
        Assert.That((before.Areas.Count, before.Hidden), Is.EqualTo((0, 1)));
        Assert.That(after.Areas.Single().People, Is.EqualTo(5));
        Assert.That(otherKind.Areas, Is.Empty);
    }

    [Test]
    public async Task Evidence_StopsAfterTheDailyNumberOfFiles_AndStartsAgainADayLater()
    {
        // Arrange
        var officer = await AddOfficerAsync();
        var area = (await Get<IConsoleAreas>().FindAsync(officer.Id, Manila))!;
        var evidence = Get<IEvidenceService>();
        for (var i = 0; i < IEvidenceService.PerDay; i++)
        {
            Assert.That((await evidence.StartAsync(officer.Id, area, EvidenceFormat.Csv)).Succeeded, Is.True);
        }

        // Act
        var tooMany = await evidence.StartAsync(officer.Id, area, EvidenceFormat.Print);
        App.Clock.Advance(TimeSpan.FromHours(25));
        var nextDay = await evidence.StartAsync(officer.Id, area, EvidenceFormat.Print);

        // Assert
        Assert.That(tooMany.MessageKey, Is.EqualTo("console_error_too_many_files"));
        Assert.That(nextDay.Succeeded, Is.True);
    }

    [Test]
    public async Task Evidence_OpensOnlyForTheOfficerWhoMadeIt()
    {
        var officer = await AddOfficerAsync();
        var colleague = await AddOfficerAsync();
        var area = (await Get<IConsoleAreas>().FindAsync(officer.Id, Manila))!;
        var number = (await Get<IEvidenceService>().StartAsync(officer.Id, area, EvidenceFormat.Print)).Value;

        Assert.That(await Get<IEvidenceService>().ReadAsync(officer.Id, area, number), Is.Not.Null);
        Assert.That(await Get<IEvidenceService>().ReadAsync(colleague.Id, area, number), Is.Null);
    }
}
