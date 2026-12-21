using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Mapathons;

public class StreetCheckService(
    ApplicationDbContext db,
    MapathonAccess access,
    IActivityLog activity,
    TimeProvider time) : IStreetCheckService
{
    public async Task<StreetToCheck?> GetStreetAsync(Guid taskId, Guid? userId, CancellationToken cancellationToken = default)
    {
        var street = await db.StreetTasks.AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new
            {
                t.Id, t.MapathonId, MapathonName = t.Mapathon!.Name, t.StreetKey, t.StreetName, t.Line, t.Mapathon.Boundary, t.Mapathon.EndsAt,
                Checks = t.Checks.Where(c => c.Kind == StreetCheckKind.Check).Select(c => c.UserId).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (street is null)
        {
            return null;
        }

        return new StreetToCheck(
            street.Id, street.MapathonId, street.MapathonName, street.StreetKey, street.StreetName,
            IsOpen: street.EndsAt is null || street.EndsAt > time.GetUtcNow(),
            IsFull: street.Checks.Count >= AnswerAgreement.PeoplePerStreet,
            CheckedByMe: userId is not null && street.Checks.Contains(userId),
            street.Boundary, street.Line);
    }

    public async Task<ServiceResult> SubmitAsync(
        Guid userId, Guid taskId, Guid submissionKey, IReadOnlyDictionary<string, string> answers, CancellationToken cancellationToken = default)
    {
        var task = await db.StreetTasks
            .Include(t => t.Mapathon)
            .Include(t => t.Checks.Where(c => c.Kind == StreetCheckKind.Check))
            .SingleOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "community_audit_missing");
        }

        // The same answers sent twice, after a lost reply or a double tap, are stored once.
        if (task.Checks.Any(c => c.UserId == userId && c.ClientId == submissionKey))
        {
            return ServiceResult.Ok("community_audit_sent_title");
        }

        if (task.Mapathon!.EndsAt is { } ends && ends <= time.GetUtcNow())
        {
            return ServiceResult.Fail(ServiceError.Conflict, "community_mapathon_ended");
        }

        if (task.Checks.Any(c => c.UserId == userId))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "community_audit_already");
        }

        if (task.Checks.Count >= AnswerAgreement.PeoplePerStreet)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "community_audit_closed");
        }

        if (!CheckQuestions.IsComplete(answers))
        {
            return ServiceResult.Fail(ServiceError.Invalid, "community_audit_pick_all");
        }

        var check = new StreetCheck
        {
            StreetTaskId = taskId,
            UserId = userId,
            Kind = StreetCheckKind.Check,
            Answers = CheckQuestions.Clean(answers),
            ClientId = submissionKey,
            CreatedAt = time.GetUtcNow()
        };
        task.Checks.Add(check);
        var inOrder = task.Checks.OrderBy(c => c.CreatedAt).Select(c => (IReadOnlyDictionary<string, string>)c.Answers).ToList();
        task.Status = AnswerAgreement.StatusAfter(inOrder);
        return await SaveAsync("community_audit_sent_title", cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, string>?> GetMyAnswersAsync(Guid taskId, Guid userId, CancellationToken cancellationToken = default)
    {
        var mine = await db.StreetChecks.AsNoTracking()
            .Where(c => c.StreetTaskId == taskId && c.UserId == userId && c.Kind == StreetCheckKind.Check)
            .SingleOrDefaultAsync(cancellationToken);
        return mine?.Answers;
    }

    public async Task<PagedList<DisputedStreet>> ListDisputedAsync(Guid moderatorId, int page, CancellationToken cancellationToken = default)
    {
        var scope = await access.ScopeOfModeratorAsync(moderatorId, cancellationToken);
        if (scope.IsEmpty)
        {
            return PagedList<DisputedStreet>.Empty;
        }

        var query = db.StreetTasks.AsNoTracking()
            .Where(t => t.Status == StreetTaskStatus.Disputed)
            .Where(t => scope.Everywhere || scope.Codes.Contains(t.Mapathon!.AreaCode))
            .Where(t => !t.Checks.Any(c => c.UserId == moderatorId && c.Kind == StreetCheckKind.Check));
        var total = await query.CountAsync(cancellationToken);
        page = PagedList<DisputedStreet>.Clamp(page, total);
        var tasks = await query
            .OrderBy(t => t.Mapathon!.CreatedAt).ThenBy(t => t.StreetKey).ThenBy(t => t.Id)
            .Skip((page - 1) * PagedList<DisputedStreet>.PageSize)
            .Take(PagedList<DisputedStreet>.PageSize)
            .Include(t => t.Mapathon)
            .Include(t => t.Checks.Where(c => c.Kind == StreetCheckKind.Check))
            .ToListAsync(cancellationToken);
        return PagedList<DisputedStreet>.Of([.. tasks.Select(Describe)], page, total);
    }

    public async Task<ServiceResult<DisputedStreet>> GetDisputedAsync(Guid moderatorId, Guid taskId, CancellationToken cancellationToken = default)
    {
        var found = await FindDisputedAsync(moderatorId, taskId, cancellationToken);
        return found.Succeeded ? ServiceResult<DisputedStreet>.Ok(Describe(found.Value)) : ServiceResult<DisputedStreet>.From(found);
    }

    public async Task<ServiceResult> SettleAsync(
        Guid moderatorId, Guid taskId, IReadOnlyDictionary<string, string> picks, CancellationToken cancellationToken = default)
    {
        var found = await FindDisputedAsync(moderatorId, taskId, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        var task = found.Value;
        var answers = InOrder(task);
        picks = CheckQuestions.Clean(picks);
        if (!AnswerAgreement.DecisionFits(answers, picks))
        {
            return ServiceResult.Fail(ServiceError.Invalid, "community_settle_pick_all");
        }

        task.Checks.Add(new StreetCheck
        {
            StreetTaskId = taskId,
            UserId = moderatorId,
            Kind = StreetCheckKind.Decision,
            Answers = new Dictionary<string, string>(picks),
            CreatedAt = time.GetUtcNow()
        });
        task.Status = AnswerAgreement.StatusAfter(answers, decided: true);
        activity.Add(moderatorId, StaffRole.Moderator, "mapathon.settle", $"street:{taskId}", new { questions = picks.Count });
        return await SaveAsync("community_settle_saved", cancellationToken);
    }

    /// <summary>The disputed street with its two checks, when this moderator looks after its area.</summary>
    private async Task<ServiceResult<StreetTask>> FindDisputedAsync(Guid moderatorId, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await db.StreetTasks
            .Include(t => t.Mapathon)
            .Include(t => t.Checks.Where(c => c.Kind == StreetCheckKind.Check))
            .SingleOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task is null)
        {
            return ServiceResult<StreetTask>.Fail(ServiceError.NotFound, "community_audit_missing");
        }

        if (!await access.CanSettleAsync(moderatorId, task.Mapathon!.AreaCode, cancellationToken))
        {
            return ServiceResult<StreetTask>.Fail(ServiceError.Forbidden, "community_settle_denied");
        }

        // One of the two answers is their own, so somebody else has to choose.
        if (task.Checks.Any(c => c.UserId == moderatorId && c.Kind == StreetCheckKind.Check))
        {
            return ServiceResult<StreetTask>.Fail(ServiceError.Forbidden, "community_settle_own");
        }

        return task.Status == StreetTaskStatus.Disputed
            ? ServiceResult<StreetTask>.Ok(task)
            : ServiceResult<StreetTask>.Fail(ServiceError.Conflict, "community_settle_done");
    }

    private static DisputedStreet Describe(StreetTask task)
    {
        var answers = InOrder(task);
        var conflicts = answers.Count < AnswerAgreement.PeoplePerStreet
            ? []
            : AnswerAgreement.Compare(answers[0], answers[1]).Conflicts
                .Select(question => new Conflict(question, answers[0][question], answers[1][question]))
                .ToList();
        return new DisputedStreet(task.Id, task.MapathonId, task.Mapathon!.Name, task.StreetName, task.StreetKey, conflicts);
    }

    /// <summary>The answers of the helpers, oldest first. Only the first two count.</summary>
    private static List<IReadOnlyDictionary<string, string>> InOrder(StreetTask task) => task.Checks
        .Where(c => c.Kind == StreetCheckKind.Check)
        .OrderBy(c => c.CreatedAt)
        .Select(c => (IReadOnlyDictionary<string, string>)c.Answers)
        .ToList();

    private async Task<ServiceResult> SaveAsync(string successKey, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(successKey);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another answer for the same street arrived at the same moment.
            return ServiceResult.Fail(ServiceError.Conflict, "mapathon_error_changed");
        }
        catch (DbUpdateException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "community_audit_already");
        }
    }
}
