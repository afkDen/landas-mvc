using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Mapathons;

public class MapathonService(
    ApplicationDbContext db,
    IAreaAccess areaAccess,
    MapathonAccess access,
    IActivityLog activity,
    TimeProvider time) : IMapathonService
{
    private const int NameMin = 3, NameMax = 80, DescriptionMax = 500, LongestMapathonDays = 90;
    private static readonly TimeSpan Philippines = TimeSpan.FromHours(8);

    public async Task<PagedList<MapathonSummary>> ListAsync(MapathonFilter filter, Guid? viewerId, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var query = db.Mapathons.AsNoTracking();
        query = filter.Show switch
        {
            "ended" => query.Where(m => m.EndsAt != null && m.EndsAt <= now),
            "mine" => query.Where(m => viewerId != null && m.OrganizerId == viewerId),
            _ => query.Where(m => m.EndsAt == null || m.EndsAt > now)
        };

        var search = PlainText.Clean(filter.Search);
        if (search is not null)
        {
            query = query.Where(m => m.Name.Contains(search) || m.Area!.Name.Contains(search));
        }

        var total = await query.CountAsync(cancellationToken);
        var page = PagedList<MapathonSummary>.Clamp(filter.Page, total);
        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .Skip((page - 1) * PagedList<MapathonSummary>.PageSize)
            .Take(PagedList<MapathonSummary>.PageSize)
            .Select(m => new
            {
                m.Id, m.Name, AreaName = m.Area!.Name, m.EndsAt,
                Total = m.Tasks.Count,
                Done = m.Tasks.Count(t => t.Status == StreetTaskStatus.Agreed || t.Status == StreetTaskStatus.Resolved)
            })
            .ToListAsync(cancellationToken);
        return PagedList<MapathonSummary>.Of(
            [.. items.Select(m => new MapathonSummary(m.Id, m.Name, m.AreaName, m.EndsAt, IsEnded(m.EndsAt, now), m.Total, m.Done))],
            page, total);
    }

    public async Task<IReadOnlyList<MapathonSummary>> OpenNowAsync(int count, CancellationToken cancellationToken = default) =>
        (await ListAsync(new MapathonFilter(), null, cancellationToken)).Items.Take(count).ToList();

    public async Task<MapathonDetails?> GetAsync(Guid id, Guid? viewerId, CancellationToken cancellationToken = default)
    {
        var mapathon = await db.Mapathons.AsNoTracking()
            .Include(m => m.Area)
            .Include(m => m.Tasks)
            .SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (mapathon is null)
        {
            return null;
        }

        var mine = viewerId is null
            ? []
            : (await db.StreetChecks.AsNoTracking()
                .Where(c => c.UserId == viewerId && c.Kind == StreetCheckKind.Check && c.StreetTask!.MapathonId == id)
                .Select(c => c.StreetTaskId)
                .ToListAsync(cancellationToken)).ToHashSet();
        var streets = mapathon.Tasks
            .OrderBy(t => t.StreetName is null).ThenBy(t => t.StreetName, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.StreetKey)
            .Select(t => new StreetRow(t.Id, t.StreetKey, t.StreetName, t.Status, mine.Contains(t.Id), t.Line))
            .ToList();
        var isEnded = IsEnded(mapathon.EndsAt, time.GetUtcNow());
        return new MapathonDetails(
            mapathon.Id, mapathon.Name, mapathon.Description, mapathon.AreaCode, mapathon.Area!.Name,
            mapathon.StartsAt, mapathon.EndsAt, isEnded, mapathon.IsDemo,
            MapathonCounts.Of(streets.Select(s => s.Status)),
            viewerId is { } viewer && await access.CanManageAsync(viewer, mapathon, cancellationToken),
            mapathon.RowVersion, mapathon.Boundary, streets, isEnded ? null : NextToCheck(streets));
    }

    public async Task<IReadOnlyList<AreaChoice>> AreaChoicesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var scope = await areaAccess.GetScopeAsync(userId, StaffRole.Organizer, cancellationToken);
        if (scope.IsEmpty)
        {
            return [];
        }

        return await db.Areas.AsNoTracking()
            .Where(a => a.Level == AreaLevel.City || a.Level == AreaLevel.Municipality || a.Level == AreaLevel.Barangay)
            .Where(a => scope.Everywhere || scope.Codes.Contains(a.Code))
            .OrderBy(a => a.Name)
            .Select(a => new AreaChoice(a.Code, a.Name, a.Level))
            .ToListAsync(cancellationToken);
    }

    public async Task<ServiceResult> CheckPlaceAsync(Guid userId, MapathonPlace place, CancellationToken cancellationToken = default)
    {
        var found = await ResolvePlaceAsync(userId, place, cancellationToken);
        return found.Succeeded ? ServiceResult.Ok() : Failures.Forward(found);
    }

    public async Task<ServiceResult<Guid>> CreateAsync(Guid userId, NewMapathon input, CancellationToken cancellationToken = default)
    {
        var words = CheckWords(input.Name, input.Description);
        if (!words.Succeeded)
        {
            return Failures.Forward<Guid>(words);
        }

        var ends = EndOfDay(input.LastDay);
        if (ends is null)
        {
            return ServiceResult<Guid>.Invalid("LastDay", "mapathon_error_day");
        }

        var place = await ResolvePlaceAsync(userId, input.Place, cancellationToken);
        if (!place.Succeeded)
        {
            return Failures.Forward<Guid>(place);
        }

        var streets = StreetListReader.Read(input.StreetsJson, place.Value);
        if (!streets.Succeeded)
        {
            return Failures.Forward<Guid>(streets);
        }

        var now = time.GetUtcNow();
        var mapathon = new Mapathon
        {
            Name = words.Value.Name,
            Description = words.Value.Description,
            Boundary = place.Value,
            AreaCode = input.Place.AreaCode,
            OrganizerId = userId,
            StartsAt = now,
            EndsAt = ends,
            CreatedAt = now,
            Tasks = [.. streets.Value.Select(s => new StreetTask { StreetKey = s.Key, StreetName = s.Name, Line = s.Line })]
        };
        db.Mapathons.Add(mapathon);
        activity.Add(userId, StaffRole.Organizer, "mapathon.create", $"mapathon:{mapathon.Id}", new { streets = mapathon.Tasks.Count });
        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<Guid>.Ok(mapathon.Id, "mapathon_created");
    }

    public async Task<ServiceResult> UpdateAsync(Guid userId, Guid id, MapathonChanges changes, CancellationToken cancellationToken = default)
    {
        var found = await FindManagedAsync(userId, id, changes.RowVersion, cancellationToken);
        if (!found.Succeeded)
        {
            return Failures.Forward(found);
        }

        var words = CheckWords(changes.Name, changes.Description);
        if (!words.Succeeded)
        {
            return Failures.Forward(words);
        }

        var ends = EndOfDay(changes.LastDay);
        if (ends is null)
        {
            return ServiceResult.Invalid("LastDay", "mapathon_error_day");
        }

        var mapathon = found.Value;
        if (IsEnded(mapathon.EndsAt, time.GetUtcNow()))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "mapathon_error_ended");
        }

        mapathon.Name = words.Value.Name;
        mapathon.Description = words.Value.Description;
        mapathon.EndsAt = ends;
        activity.Add(userId, StaffRole.Organizer, "mapathon.edit", $"mapathon:{id}");
        return await SaveAsync("mapathon_saved", cancellationToken);
    }

    public async Task<ServiceResult> CloseAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var found = await FindManagedAsync(userId, id, rowVersion, cancellationToken);
        if (!found.Succeeded)
        {
            return Failures.Forward(found);
        }

        var mapathon = found.Value;
        var now = time.GetUtcNow();
        if (IsEnded(mapathon.EndsAt, now))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "mapathon_error_ended");
        }

        // The table needs the start to come before the end.
        mapathon.EndsAt = mapathon.StartsAt is { } start && start >= now ? start.AddSeconds(1) : now;
        activity.Add(userId, StaffRole.Organizer, "mapathon.close", $"mapathon:{id}");
        return await SaveAsync("mapathon_closed", cancellationToken);
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var found = await FindManagedAsync(userId, id, rowVersion, cancellationToken);
        if (!found.Succeeded)
        {
            return Failures.Forward(found);
        }

        var streets = await db.StreetTasks.CountAsync(t => t.MapathonId == id, cancellationToken);
        db.Mapathons.Remove(found.Value);
        activity.Add(userId, StaffRole.Organizer, "mapathon.delete", $"mapathon:{id}", new { streets });
        return await SaveAsync("mapathon_deleted", cancellationToken);
    }

    /// <summary>The mapathon, tracked, when the person may manage it. The row version is the one the form showed.</summary>
    private async Task<ServiceResult<Mapathon>> FindManagedAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var mapathon = await db.Mapathons.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (mapathon is null)
        {
            return ServiceResult<Mapathon>.Fail(ServiceError.NotFound, "community_mapathon_missing");
        }

        if (!await access.CanManageAsync(userId, mapathon, cancellationToken))
        {
            return ServiceResult<Mapathon>.Fail(ServiceError.Forbidden, "mapathon_error_not_yours");
        }

        db.Entry(mapathon).Property(m => m.RowVersion).OriginalValue = rowVersion;
        return ServiceResult<Mapathon>.Ok(mapathon);
    }

    private async Task<ServiceResult> SaveAsync(string successKey, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(successKey);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "mapathon_error_changed");
        }
    }

    /// <summary>The place a mapathon is in and the shape to walk. An admin or organizer of the place only.</summary>
    private async Task<ServiceResult<MultiPolygon>> ResolvePlaceAsync(Guid userId, MapathonPlace place, CancellationToken cancellationToken)
    {
        var area = await db.Areas.AsNoTracking().SingleOrDefaultAsync(a => a.Code == place.AreaCode, cancellationToken);
        if (area is null || area.Level is AreaLevel.Region or AreaLevel.Province)
        {
            return ServiceResult<MultiPolygon>.Invalid("AreaCode", "mapathon_error_area_pick");
        }

        if (!await areaAccess.CanActAsync(userId, StaffRole.Organizer, area.Code, cancellationToken))
        {
            return ServiceResult<MultiPolygon>.Fail(ServiceError.Forbidden, "console_mapathon_new_not_allowed");
        }

        var typedBox = place is { West: { } west, South: { } south, East: { } east, North: { } north }
            ? MapathonShape.FromBox(west, south, east, north)
            : null;
        var shape = !string.IsNullOrWhiteSpace(place.ShapeGeoJson) ? MapathonShape.FromGeoJson(place.ShapeGeoJson) : typedBox;
        if (shape is null)
        {
            // Nothing was drawn: the chosen place itself, when it is small enough to walk.
            return area.Boundary is { } outline && Math.Max(outline.EnvelopeInternal.Width, outline.EnvelopeInternal.Height) <= MapathonShape.MaxSpanDegrees
                ? ServiceResult<MultiPolygon>.Ok(outline)
                : ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_draw");
        }

        if (shape.Succeeded && area.Boundary is { } boundary && !boundary.Contains(shape.Value.Centroid))
        {
            return ServiceResult<MultiPolygon>.Invalid("Shape", "mapathon_error_shape_elsewhere");
        }

        return shape;
    }

    private static ServiceResult<(string Name, string? Description)> CheckWords(string? name, string? description)
    {
        var cleanName = PlainText.Clean(name);
        if (cleanName is null || cleanName.Length < NameMin || cleanName.Length > NameMax)
        {
            return ServiceResult<(string, string?)>.Invalid("Name", "console_mapathon_new_no_name");
        }

        var cleanDescription = PlainText.Clean(description);
        return cleanDescription?.Length > DescriptionMax
            ? ServiceResult<(string, string?)>.Invalid("Description", "mapathon_error_description")
            : ServiceResult<(string, string?)>.Ok((cleanName, cleanDescription));
    }

    /// <summary>The last moment of the day in the Philippines, or null when that day is in the past or too far away.</summary>
    private DateTimeOffset? EndOfDay(DateOnly day)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(Philippines).DateTime);
        if (day < today || day > today.AddDays(LongestMapathonDays - 1))
        {
            return null;
        }

        return new DateTimeOffset(day.AddDays(1).ToDateTime(TimeOnly.MinValue), Philippines).AddTicks(-1);
    }

    private static bool IsEnded(DateTimeOffset? endsAt, DateTimeOffset now) => endsAt is not null && endsAt <= now;

    /// <summary>Streets waiting for a second person come first, so pairs finish. Named streets come before unnamed ones.</summary>
    private static Guid? NextToCheck(IReadOnlyList<StreetRow> streets) => streets
        .Where(s => !s.CheckedByMe && s.Status is StreetTaskStatus.Open or StreetTaskStatus.One)
        .OrderByDescending(s => s.Status == StreetTaskStatus.One)
        .ThenBy(s => s.Name is null)
        .Select(s => (Guid?)s.Id)
        .FirstOrDefault();
}
