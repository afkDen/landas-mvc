using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

public class BusyAreaService(ApplicationDbContext db, NearestStation stations, TimeProvider time) : IBusyAreaService
{
    private const int Months = 12;

    public DateOnly Since
    {
        get
        {
            var today = PhilippineTime.Today(time);
            return new DateOnly(today.Year, today.Month, 1).AddMonths(-Months);
        }
    }

    public async Task<BusyAreaResult> FindAsync(ConsoleArea area, string? kindCode, CancellationToken cancellationToken = default)
    {
        // Today is left out, so nobody can watch the numbers move as one report comes in.
        var since = PhilippineTime.StartOf(Since);
        var until = PhilippineTime.StartOf(PhilippineTime.Today(time));
        var reports = db.Reports.AsNoTracking().Where(r => area.Codes.Contains(r.AreaCode!)
            && r.CreatedAt >= since && r.CreatedAt < until && r.MergedIntoId == null
            && r.Status != ReportStatus.Rejected && r.Status != ReportStatus.Merged && r.Status != ReportStatus.Held
            && (string.IsNullOrEmpty(kindCode) || r.KindCode == kindCode));

        var sightings = await reports
            .Select(r => new Sighting(r.Id, r.KindCode, r.Location.Y, r.Location.X))
            .ToListAsync(cancellationToken);
        var reporters = await reports
            .Where(r => r.ReporterId != null && r.Reporter!.Trust >= 0)
            .Select(r => new Witness(r.Id, r.ReporterId!.Value))
            .ToListAsync(cancellationToken);
        var voters = await reports
            .SelectMany(r => r.Votes)
            .Where(v => v.UserId != null && v.Kind == VoteKind.StillThere && v.Weight > 0)
            .Select(v => new Witness(v.ReportId, v.UserId!.Value))
            .ToListAsync(cancellationToken);
        return BusyAreas.Count(sightings, reporters.Concat(voters));
    }

    public async Task<IReadOnlyList<NamedBusyArea>> NameAsync(
        IReadOnlyList<BusyArea> busyAreas, CancellationToken cancellationToken = default)
    {
        var kinds = await db.ProblemKinds.AsNoTracking().ToDictionaryAsync(k => k.Code, cancellationToken);
        await stations.LoadAsync(cancellationToken);
        return [.. busyAreas.Select(a => new NamedBusyArea(
            a, stations.Find((a.South + a.North) / 2, (a.West + a.East) / 2), kinds[a.KindCode]))];
    }
}
