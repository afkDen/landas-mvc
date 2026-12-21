using System.Text.RegularExpressions;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Mapathons;

public partial class MapathonResultsService(ApplicationDbContext db, MapathonAccess access) : IMapathonResultsService
{
    public async Task<ServiceResult<MapathonResultsPage>> GetAsync(
        Guid userId, Guid mapathonId, StreetTaskStatus? status, int page, CancellationToken cancellationToken = default)
    {
        var found = await LoadAsync(userId, mapathonId, cancellationToken);
        if (!found.Succeeded)
        {
            return ServiceResult<MapathonResultsPage>.From(found);
        }

        var (mapathon, results) = found.Value;
        var shown = results.Where(r => status is null || r.Status == status).ToList();
        page = PagedList<StreetResult>.Clamp(page, shown.Count);
        var pageItems = shown.Skip((page - 1) * PagedList<StreetResult>.PageSize).Take(PagedList<StreetResult>.PageSize).ToList();
        return ServiceResult<MapathonResultsPage>.Ok(new MapathonResultsPage(
            mapathon.Id, mapathon.Name, MapathonCounts.Of(results.Select(r => r.Status)), status,
            PagedList<StreetResult>.Of(pageItems, page, shown.Count)));
    }

    public async Task<ServiceResult<CsvFile>> ExportCsvAsync(Guid userId, Guid mapathonId, CancellationToken cancellationToken = default)
    {
        var found = await LoadAsync(userId, mapathonId, cancellationToken);
        if (!found.Succeeded)
        {
            return ServiceResult<CsvFile>.From(found);
        }

        var (mapathon, results) = found.Value;
        var header = CsvText.Row(["street_key", "street_name", "status", .. CheckQuestions.Ids]);
        var rows = results.Select(r => CsvText.Row(
            [r.Key, r.Name, r.Status.ToString().ToLowerInvariant(), .. CheckQuestions.Ids.Select(q => r.Verified.GetValueOrDefault(q))]));
        var name = SlugPattern().Replace(mapathon.Name.ToLowerInvariant(), "-").Trim('-');
        return ServiceResult<CsvFile>.Ok(new CsvFile($"{(name.Length == 0 ? "mapathon" : name)}-streets.csv", CsvText.ToFile([header, .. rows])));
    }

    private async Task<ServiceResult<(Mapathon, List<StreetResult>)>> LoadAsync(Guid userId, Guid mapathonId, CancellationToken cancellationToken)
    {
        var mapathon = await db.Mapathons.AsNoTracking()
            .Include(m => m.Tasks).ThenInclude(t => t.Checks)
            .AsSplitQuery()
            .SingleOrDefaultAsync(m => m.Id == mapathonId, cancellationToken);
        if (mapathon is null)
        {
            return ServiceResult<(Mapathon, List<StreetResult>)>.Fail(ServiceError.NotFound, "community_mapathon_missing");
        }

        if (!await access.CanManageAsync(userId, mapathon, cancellationToken))
        {
            return ServiceResult<(Mapathon, List<StreetResult>)>.Fail(ServiceError.Forbidden, "mapathon_error_not_yours");
        }

        var results = mapathon.Tasks
            .OrderBy(t => t.StreetName is null).ThenBy(t => t.StreetName, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.StreetKey)
            .Select(t => new StreetResult(t.StreetKey, t.StreetName, t.Status, VerifiedAnswers(t)))
            .ToList();
        return ServiceResult<(Mapathon, List<StreetResult>)>.Ok((mapathon, results));
    }

    /// <summary>Only a street that is done has verified answers.</summary>
    private static IReadOnlyDictionary<string, string> VerifiedAnswers(StreetTask task)
    {
        if (!AnswerAgreement.IsDone(task.Status))
        {
            return new Dictionary<string, string>();
        }

        var checks = task.Checks.Where(c => c.Kind == StreetCheckKind.Check).OrderBy(c => c.CreatedAt)
            .Select(c => (IReadOnlyDictionary<string, string>)c.Answers).ToList();
        var decision = task.Checks.FirstOrDefault(c => c.Kind == StreetCheckKind.Decision)?.Answers;
        return AnswerAgreement.FinalAnswers(checks, decision);
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugPattern();
}
