using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Console;

public class ConsoleAreas(ApplicationDbContext db, IAreaAccess access) : IConsoleAreas
{
    public async Task<IReadOnlyList<AreaChoice>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var scope = await access.GetScopeAsync(userId, StaffRole.Officer, cancellationToken);
        return await db.Areas.AsNoTracking()
            .Where(a => scope.Everywhere || scope.Codes.Contains(a.Code))
            .OrderBy(a => a.Name)
            .Select(a => new AreaChoice(a.Code, a.Name, a.IsDemo))
            .ToListAsync(cancellationToken);
    }

    public async Task<ConsoleArea?> FindAsync(Guid userId, string? code, CancellationToken cancellationToken = default)
    {
        var scope = await access.GetScopeAsync(userId, StaffRole.Officer, cancellationToken);
        code = string.IsNullOrEmpty(code) ? await FindBusiestAsync(scope, cancellationToken) : code;
        if (code is null || !scope.Covers(code))
        {
            return null;
        }

        var areas = await db.Areas.AsNoTracking()
            .Select(a => new { a.Code, a.Name, a.IsDemo, a.ParentCode })
            .ToListAsync(cancellationToken);
        var chosen = areas.SingleOrDefault(a => a.Code == code);
        if (chosen is null)
        {
            return null;
        }

        // The chosen area and everything below it, one level at a time.
        var codes = new List<string> { code };
        for (var i = 0; i < codes.Count; i++)
        {
            codes.AddRange(areas.Where(a => a.ParentCode == codes[i] && !codes.Contains(a.Code)).Select(a => a.Code));
        }

        return new ConsoleArea(chosen.Code, chosen.Name, chosen.IsDemo, codes);
    }

    private async Task<string?> FindBusiestAsync(AreaScope scope, CancellationToken cancellationToken) =>
        await db.Areas.AsNoTracking()
            .Where(a => scope.Everywhere || scope.Codes.Contains(a.Code))
            .OrderByDescending(a => db.Reports.Count(r => r.AreaCode == a.Code && r.Status == ReportStatus.Verified))
            .ThenBy(a => a.Name)
            .Select(a => a.Code)
            .FirstOrDefaultAsync(cancellationToken);
}
