using Landas.Web.Models.Entities;
using Landas.Web.Services.Console;

namespace Landas.Tests.Staff;

[TestFixture]
public class RepairRulesTests
{
    [TestCase(ReportStatus.Verified, null, BarrierStage.NeedsPlan)]
    [TestCase(ReportStatus.Verified, RepairStatus.Registered, BarrierStage.Planned)]
    [TestCase(ReportStatus.Verified, RepairStatus.Scheduled, BarrierStage.Planned)]
    [TestCase(ReportStatus.Pending, RepairStatus.Done, BarrierStage.Checking)]
    [TestCase(ReportStatus.Verified, RepairStatus.Done, BarrierStage.StillThere)]
    [TestCase(ReportStatus.Verified, RepairStatus.Resolved, BarrierStage.StillThere)]
    [TestCase(ReportStatus.Cleared, RepairStatus.Resolved, BarrierStage.Fixed)]
    [TestCase(ReportStatus.Cleared, RepairStatus.Done, BarrierStage.Fixed)]
    [TestCase(ReportStatus.Pending, null, null)]
    [TestCase(ReportStatus.Rejected, RepairStatus.Registered, null)]
    [TestCase(ReportStatus.Cleared, null, null)]
    public void StageOf_FollowsWhatWalkersSay(ReportStatus report, RepairStatus? repair, BarrierStage? expected) =>
        Assert.That(RepairRules.StageOf(report, repair), Is.EqualTo(expected));

    [TestCase(BarrierStage.NeedsPlan, false)]
    [TestCase(BarrierStage.Planned, true)]
    [TestCase(BarrierStage.StillThere, true)]
    [TestCase(BarrierStage.Checking, false)]
    [TestCase(BarrierStage.Fixed, false)]
    public void APlan_CanChangeOnlyWhileTheOfficeHasWorkToDo(BarrierStage stage, bool expected)
    {
        Assert.That(RepairRules.CanEdit(stage), Is.EqualTo(expected));
        Assert.That(RepairRules.CanMarkDone(stage), Is.EqualTo(expected));
    }

    [TestCase(BarrierStage.Planned, false, true)]
    [TestCase(BarrierStage.Planned, true, false)]
    [TestCase(BarrierStage.StillThere, false, false)]
    [TestCase(BarrierStage.Fixed, false, false)]
    public void APlan_CanBeDeletedOnlyBeforeTheWork(BarrierStage stage, bool wasDone, bool expected) =>
        Assert.That(RepairRules.CanDelete(stage, wasDone), Is.EqualTo(expected));
}
