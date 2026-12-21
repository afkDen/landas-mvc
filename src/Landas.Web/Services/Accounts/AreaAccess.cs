using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Accounts;

public class AreaAccess(ApplicationDbContext db) : IAreaAccess
{
    public async Task<bool> CanActAsync(Guid userId, StaffRole role, string? areaCode, CancellationToken cancellationToken = default)
    {
        var scope = await GetScopeAsync(userId, role, cancellationToken);
        return scope.Covers(areaCode);
    }

    public async Task<AreaScope> GetScopeAsync(Guid userId, StaffRole role, CancellationToken cancellationToken = default)
    {
        var grants = await db.RoleGrants.AsNoTracking()
            .Where(g => g.UserId == userId && (g.Role == role || g.Role == StaffRole.Admin))
            .Select(g => new { g.Role, g.AreaCode })
            .ToListAsync(cancellationToken);
        if (grants.Any(g => g.Role == StaffRole.Admin))
        {
            return new AreaScope(true, []);
        }

        if (grants.Count == 0)
        {
            return new AreaScope(false, []);
        }

        var areas = await db.Areas.AsNoTracking()
            .Select(a => new { a.Code, a.ParentCode })
            .ToListAsync(cancellationToken);
        var children = areas.Where(a => a.ParentCode is not null).ToLookup(a => a.ParentCode!, a => a.Code);

        // Start with the granted areas and keep adding the areas below them.
        var codes = new HashSet<string>();
        var waiting = new Queue<string>(grants.Select(g => g.AreaCode!));
        while (waiting.TryDequeue(out var code))
        {
            if (!codes.Add(code))
            {
                continue;
            }

            foreach (var child in children[code])
            {
                waiting.Enqueue(child);
            }
        }

        return new AreaScope(false, [.. codes]);
    }
}
