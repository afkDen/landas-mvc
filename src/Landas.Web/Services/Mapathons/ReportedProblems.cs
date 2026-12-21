using Landas.Web.Data;
using Landas.Web.Localization;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Mapathons;

public class ReportedProblems(ApplicationDbContext db, TimeProvider time) : IReportedProblems
{
    /// <summary>Problems people can still confirm or close: not held, rejected, merged, cleared or run out.</summary>
    private static readonly ReportStatus[] Live = [ReportStatus.Open, ReportStatus.Pending, ReportStatus.Verified];

    public async Task<IReadOnlyList<ReportedProblem>> LatestAsync(int count, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var filipino = TranslationFiles.IsFilipino;
        var rows = await db.Reports.AsNoTracking()
            .Where(r => Live.Contains(r.Status) && (r.ExpiresAt == null || r.ExpiresAt > now))
            .OrderByDescending(r => r.CreatedAt)
            .Take(count)
            .Select(r => new { r.Id, r.Kind!.NameEn, r.Kind.NameFil, AreaName = r.Area == null ? null : r.Area.Name, r.CreatedAt })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ReportedProblem(r.Id, filipino ? r.NameFil : r.NameEn, r.AreaName, r.CreatedAt))];
    }
}
