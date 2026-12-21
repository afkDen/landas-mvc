using System.Text.Json;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Landas.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Stations;

public class StationService(ApplicationDbContext db, IAreaAccess access, IActivityLog activity, TimeProvider time) : IStationService
{
    public const int PageSize = 10;

    /// <summary>Repairs may start at most this long ago and end at most this far ahead.</summary>
    private const int LongestPlanDays = 366;
    private static readonly TimeSpan PhilippineTime = TimeSpan.FromHours(8);

    public async Task<IReadOnlyDictionary<string, FacilityStatusAnswer>?> GetStatusAsync(
        string slug, CancellationToken cancellationToken = default)
    {
        var station = await db.Stations.AsNoTracking()
            .Include(s => s.Facilities)
            .SingleOrDefaultAsync(s => s.Slug == slug, cancellationToken);
        return station?.Facilities.ToDictionary(
            f => f.Key[(f.Key.IndexOf('/') + 1)..],
            f => new FacilityStatusAnswer(
                f.Kind,
                f.Label,
                JsonNamingPolicy.SnakeCaseLower.ConvertName(f.Status.ToString()),
                f.UpdatedAt, f.PlannedFrom, f.PlannedUntil, f.Source));
    }

    public async Task<ServiceResult> SayAsync(
        Guid userId, string slug, string facilityId, bool working, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var key = $"{slug}/{facilityId}";
        if (!await db.Facilities.AnyAsync(f => f.Key == key, cancellationToken))
        {
            return NotFound();
        }

        // An account too new to vote on a report has no say here either. It is thanked all the same, so nobody learns how
        // to get around it.
        var person = await db.Users.Where(u => u.Id == userId).Select(u => new { u.Trust, u.CreatedAt }).SingleAsync(cancellationToken);
        if (ReportRules.VoteWeight(person.Trust, person.CreatedAt, now) == 0)
        {
            return ServiceResult.Ok("station_report_thanks");
        }

        // The staff of the station know best, so their news stays for as long as news lasts. The saving statement itself
        // checks it, because they may be typing right now.
        var status = working ? FacilityStatus.Working : FacilityStatus.OutOfOrder;
        var newsFrom = now - FacilityReading.NewsLasts;
        var open = db.Facilities.Where(f => f.Key == key
            && (f.Source != FacilitySource.VenueManager || f.UpdatedAt == null || f.UpdatedAt < newsFrom));
        var changed = await open.ExecuteUpdateAsync(set => set
            .SetProperty(f => f.Status, status)
            .SetProperty(f => f.Source, FacilitySource.Walker)
            .SetProperty(f => f.UpdatedById, userId)
            .SetProperty(f => f.UpdatedAt, now), cancellationToken);
        return changed == 1
            ? ServiceResult.Ok("station_report_thanks")
            : ServiceResult.Fail(ServiceError.Conflict, "station_report_staff");
    }

    public async Task<StationList> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default)
    {
        var scope = await access.GetScopeAsync(userId, StaffRole.VenueManager, cancellationToken);
        var words = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var stations = db.Stations.AsNoTracking().Where(s => scope.Everywhere || scope.Codes.Contains(s.AreaCode!));
        if (words is not null)
        {
            stations = stations.Where(s => s.Name.Contains(words) || s.OtherNames!.Contains(words) || s.LineName.Contains(words));
        }

        var pageCount = Math.Max(1, (int)Math.Ceiling(await stations.CountAsync(cancellationToken) / (double)PageSize));
        page = Math.Clamp(page, 1, pageCount);
        var rows = await stations.OrderBy(s => s.Line).ThenBy(s => s.Order).ThenBy(s => s.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Include(s => s.Facilities)
            .ToListAsync(cancellationToken);
        return new StationList([.. rows.Select(s => new StationRow(s.Slug, s.Name, s.LineName, Views(s)))], words, page, pageCount);
    }

    public async Task<ServiceResult<StationView>> GetAsync(Guid userId, string slug, CancellationToken cancellationToken = default)
    {
        var station = await db.Stations.AsNoTracking()
            .Include(s => s.Facilities).Include(s => s.Area)
            .SingleOrDefaultAsync(s => s.Slug == slug, cancellationToken);
        if (station is null)
        {
            return ServiceResult<StationView>.Fail(ServiceError.NotFound, "venue_error_gone");
        }

        if (!await access.CanActAsync(userId, StaffRole.VenueManager, station.AreaCode, cancellationToken))
        {
            return ServiceResult<StationView>.Fail(ServiceError.Forbidden, "venue_error_area");
        }

        return ServiceResult<StationView>.Ok(new StationView(
            station.Slug, station.Name, station.LineName, station.Area?.Name, Views(station), await IsAdminAsync(userId, cancellationToken),
            OnMap: station.Area?.IsDemo != true));
    }

    public async Task<ServiceResult<FacilityPage>> GetFacilityAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(userId, id, cancellationToken);
        return found.Succeeded
            ? ServiceResult<FacilityPage>.Ok(new FacilityPage(
                View(found.Value), found.Value.Station!.Slug, found.Value.Station.Name, await IsAdminAsync(userId, cancellationToken)))
            : ServiceResult<FacilityPage>.Fail(found.Error, found.MessageKey!);
    }

    public async Task<ServiceResult> UpdateStatusAsync(
        Guid userId, Guid id, FacilityNews news, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        if (!DatesMakeSense(news, now))
        {
            return ServiceResult.Invalid(nameof(news.RepairsUntil), "station_staff_error_dates");
        }

        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        var facility = found.Value;
        if (news.Working is { } working)
        {
            facility.Status = working ? FacilityStatus.Working : FacilityStatus.OutOfOrder;
            facility.Source = FacilitySource.VenueManager;
            facility.UpdatedById = userId;
            facility.UpdatedAt = now;
        }

        // From the start of the first day to the last second of the last day, in Philippine time.
        facility.PlannedFrom = StartOfDay(news.RepairsFrom);
        facility.PlannedUntil = StartOfDay(news.RepairsUntil?.AddDays(1))?.AddSeconds(-1);
        return await SaveAsync(userId, facility, rowVersion, "facility.update", "station_staff_saved", cancellationToken, news);
    }

    public async Task<ServiceResult> AddFacilityAsync(
        Guid userId, string slug, FacilityKind kind, string? label, CancellationToken cancellationToken = default)
    {
        if (!await IsAdminAsync(userId, cancellationToken))
        {
            return Forbidden();
        }

        var station = await db.Stations.Include(s => s.Facilities).SingleOrDefaultAsync(s => s.Slug == slug, cancellationToken);
        if (station is null)
        {
            return NotFound();
        }

        var facility = new Facility { StationId = station.Id, Kind = kind, Label = Clean(label), Key = NextKey(station, kind) };
        db.Facilities.Add(facility);
        activity.Add(userId, StaffRole.Admin, "facility.add", $"facility:{facility.Key}");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two admins added the same kind at the same moment and got the same number.
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }

        return ServiceResult.Ok("venue_facility_added");
    }

    public async Task<ServiceResult> EditFacilityAsync(
        Guid userId, Guid id, FacilityKind kind, string? label, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (!await IsAdminAsync(userId, cancellationToken))
        {
            return Forbidden();
        }

        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        found.Value.Kind = kind;
        found.Value.Label = Clean(label);
        return await SaveAsync(userId, found.Value, rowVersion, "facility.edit", "venue_facility_saved", cancellationToken);
    }

    public async Task<ServiceResult> DeleteFacilityAsync(
        Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (!await IsAdminAsync(userId, cancellationToken))
        {
            return Forbidden();
        }

        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        db.Facilities.Remove(found.Value);
        return await SaveAsync(userId, found.Value, rowVersion, "facility.delete", "venue_facility_deleted", cancellationToken);
    }

    /// <summary>The facility with its station, if this person may act there.</summary>
    private async Task<ServiceResult<Facility>> FindAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var facility = await db.Facilities.Include(f => f.Station).SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (facility is null)
        {
            return ServiceResult<Facility>.Fail(ServiceError.NotFound, "venue_error_gone");
        }

        return await access.CanActAsync(userId, StaffRole.VenueManager, facility.Station!.AreaCode, cancellationToken)
            ? ServiceResult<Facility>.Ok(facility)
            : ServiceResult<Facility>.Fail(ServiceError.Forbidden, "venue_error_area");
    }

    private async Task<ServiceResult> SaveAsync(
        Guid userId, Facility facility, byte[] rowVersion, string action, string message, CancellationToken cancellationToken,
        object? details = null)
    {
        // The row must still be the one the person saw on the page.
        db.Entry(facility).Property(f => f.RowVersion).OriginalValue = rowVersion;
        var role = await IsAdminAsync(userId, cancellationToken) ? StaffRole.Admin : StaffRole.VenueManager;
        activity.Add(userId, role, action, $"facility:{facility.Key}", details);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }

        return ServiceResult.Ok(message);
    }

    private Task<bool> IsAdminAsync(Guid userId, CancellationToken cancellationToken) =>
        access.CanActAsync(userId, StaffRole.Admin, null, cancellationToken);

    private IReadOnlyList<FacilityView> Views(Station station) =>
        [.. station.Facilities.OrderBy(f => f.Kind).ThenBy(f => f.Key).Select(View)];

    private FacilityView View(Facility f) => new(
        f.Id, f.Key, f.Kind, f.Label, FacilityReading.Read(f.Status, f.UpdatedAt, f.PlannedFrom, f.PlannedUntil, time.GetUtcNow()),
        f.Source, f.UpdatedAt, f.PlannedFrom, f.PlannedUntil, f.RowVersion);

    private static bool DatesMakeSense(FacilityNews news, DateTimeOffset now)
    {
        if (news.RepairsFrom is null && news.RepairsUntil is null)
        {
            return true;
        }

        // With only one of the two dates every comparison below is false.
        var today = DateOnly.FromDateTime(now.ToOffset(PhilippineTime).DateTime);
        return news.RepairsFrom >= today.AddDays(-LongestPlanDays) && news.RepairsFrom <= news.RepairsUntil && news.RepairsUntil >= today && news.RepairsUntil <= today.AddDays(LongestPlanDays);
    }

    private static DateTimeOffset? StartOfDay(DateOnly? day) =>
        day is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), PhilippineTime).ToUniversalTime() : null;

    /// <summary>"mrt3-taft-avenue/elevator-3" when 2 is the highest number so far.</summary>
    private static string NextKey(Station station, FacilityKind kind)
    {
        var start = $"{station.Slug}/{kind.ToString().ToLowerInvariant()}-";
        var highest = station.Facilities.Where(f => f.Key.StartsWith(start, StringComparison.Ordinal))
            .Select(f => int.TryParse(f.Key[start.Length..], out var number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"{start}{highest + 1}";
    }

    private static string? Clean(string? label) => string.IsNullOrWhiteSpace(label) ? null : label.Trim();

    private static ServiceResult NotFound() => ServiceResult.Fail(ServiceError.NotFound, "venue_error_gone");
    private static ServiceResult Forbidden() => ServiceResult.Fail(ServiceError.Forbidden, "venue_error_area");
}
