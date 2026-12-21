using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Console;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Staff;

/// <summary>Officers, admins, barriers and plans for the console and admin tests.</summary>
public abstract class StaffDatabaseTest : DatabaseTest
{
    protected const string Manila = "1380600000";
    protected const string Makati = "1380300000";

    protected DateOnly Today => DateOnly.FromDateTime(App.Clock.GetUtcNow().AddHours(8).DateTime);

    protected async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        var result = await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        Assert.That(result.Succeeded, Is.True);
        return user;
    }

    protected Task<ApplicationUser> AddOfficerAsync(string areaCode = Manila) => AddStaffAsync(StaffRole.Officer, areaCode);

    protected Task<ApplicationUser> AddAdminAsync() => AddStaffAsync(StaffRole.Admin, null);

    /// <summary>An area of its own, so counts in one test do not see the rows of another.</summary>
    protected async Task<string> AddAreaAsync(string? parentCode = null)
    {
        var code = Random.Shared.NextInt64(2_000_000_000, 9_000_000_000).ToString();
        Db.Areas.Add(new Area { Code = code, Name = $"Area {code}", Level = AreaLevel.City, ParentCode = parentCode });
        await Db.SaveChangesAsync();
        return code;
    }

    protected async Task<Report> AddReportAsync(
        string areaCode = Manila, ReportStatus status = ReportStatus.Verified, string kind = "broken_surface",
        Guid? reporterId = null, int daysAgo = 5)
    {
        var isLasting = kind is "broken_surface" or "no_curb_ramp";
        var report = new Report
        {
            KindCode = kind,
            Tier = isLasting ? ProblemTier.Permanent : ProblemTier.Temporary,
            Status = status,
            Location = GeoShapes.Point(120.9861, 14.5811),
            AreaCode = areaCode,
            ReporterId = reporterId,
            Note = "words of the reporter",
            CreatedAt = App.Clock.GetUtcNow().AddDays(-daysAgo),
            ExpiresAt = isLasting ? null : App.Clock.GetUtcNow().AddDays(1),
            VerifiedAt = isLasting ? App.Clock.GetUtcNow().AddDays(-1) : null
        };
        Db.Reports.Add(report);
        await Db.SaveChangesAsync();
        return report;
    }

    /// <summary>A confirmed barrier with a saved plan.</summary>
    protected async Task<Repair> AddPlanAsync(ApplicationUser officer, string areaCode = Manila, DateOnly? plannedFor = null)
    {
        var report = await AddReportAsync(areaCode);
        var result = await Get<IRepairService>().CreateAsync(officer.Id, report.Id, new RepairForm { PlannedFor = plannedFor, Note = "Order 7" });
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        return await StoredRepairAsync(report.Id);
    }

    protected Task<Repair> StoredRepairAsync(Guid reportId) => Reload().Repairs.AsNoTracking()
        .Include(r => r.Report).Include(r => r.Updates).SingleAsync(r => r.ReportId == reportId);

    protected Task<bool> WasLoggedAsync(Guid userId, string action) =>
        Db.ActivityLogs.AnyAsync(a => a.ActorId == userId && a.Action == action);
}
