using Landas.Web.Data;
using Landas.Web.Localization;
using Landas.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Admin;

public class ActivityHistory(ApplicationDbContext db) : IActivityHistory
{
    public async Task<ActivityPage> ListAsync(
        string? subject, string? who, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        who = who?.Trim().ToUpperInvariant();
        var found = db.ActivityLogs.AsNoTracking()
            .Where(a => string.IsNullOrEmpty(subject) || a.Action.StartsWith(subject + "."))
            .Where(a => string.IsNullOrEmpty(who) || db.Users.Any(u => u.Id == a.ActorId && u.NormalizedUserName!.Contains(who)));
        var total = await found.CountAsync(cancellationToken);
        var rows = await found.OrderByDescending(a => a.Id)
            .Skip((PagerPage.For(page, total, pageSize).Page - 1) * pageSize).Take(pageSize)
            .Select(a => new
            {
                a.Action,
                a.Role,
                Who = db.Users.Where(u => u.Id == a.ActorId).Select(u => u.UserName).FirstOrDefault(),
                HasActor = a.ActorId != null,
                a.Target,
                a.At
            })
            .ToListAsync(cancellationToken);
        var names = await NameTargetsAsync([.. rows.Select(r => r.Target)], cancellationToken);
        return new ActivityPage(
            [.. rows.Select(r => new ActivityRow(r.Action, r.Role, r.Who, r.HasActor, r.Target is null ? null : names.GetValueOrDefault(r.Target), r.At))],
            total);
    }

    /// <summary>
    /// Turns "area:1380600000" into a name people know. A long id says nothing to a reader, so reports get no name.
    /// </summary>
    private async Task<Dictionary<string, string>> NameTargetsAsync(List<string?> targets, CancellationToken cancellationToken)
    {
        var people = await db.Users.AsNoTracking().Where(u => targets.Contains("user:" + u.Id))
            .Select(u => new { u.Id, u.UserName }).ToListAsync(cancellationToken);
        var areas = await db.Areas.AsNoTracking().Select(a => new { a.Code, a.Name })
            .ToDictionaryAsync(a => a.Code, a => a.Name, cancellationToken);

        var kinds = await db.ProblemKinds.AsNoTracking().ToDictionaryAsync(k => k.Code, cancellationToken);

        var names = people.ToDictionary(p => $"user:{p.Id}", p => p.UserName!);
        foreach (var target in targets.OfType<string>().Distinct())
        {
            // "area:{code}", "kind:{code}" or "evidence:{area code}:{file number}"
            var parts = target.Split(':');
            var name = parts switch
            {
                ["area", var code] => areas.GetValueOrDefault(code, code),
                ["kind", var code] => kinds.TryGetValue(code, out var kind) ? kind.Name() : code,
                ["evidence", var code, var number] => $"{areas.GetValueOrDefault(code, code)}, {number}",
                _ => null
            };
            if (name is not null)
            {
                names[target] = name;
            }
        }

        return names;
    }
}
