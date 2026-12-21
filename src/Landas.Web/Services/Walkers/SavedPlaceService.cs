using System.Data;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Walkers;

public class SavedPlaceService(ApplicationDbContext db, TimeProvider time) : ISavedPlaceService
{
    // The Philippines, with some sea around it. A spot outside it is a typing mistake.
    private const double South = 4, North = 22, West = 116, East = 127;
    private const int NameMax = 200;
    private const int KindMax = 40;

    public async Task<SavedPlacePage> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default)
    {
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var mine = db.SavedPlaces.AsNoTracking().Where(p => p.UserId == userId);

        var shortcuts = await mine.Where(p => p.Shortcut != null).ToListAsync(cancellationToken);
        var others = mine.Where(p => p.Shortcut == null);
        if (search is not null)
        {
            others = others.Where(p => p.Name.Contains(search) || (p.AreaName != null && p.AreaName.Contains(search)));
        }

        var total = await others.CountAsync(cancellationToken);
        var pager = PagerPage.For(page, total, ISavedPlaceService.PageSize);
        var rows = await others.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((pager.Page - 1) * ISavedPlaceService.PageSize).Take(ISavedPlaceService.PageSize)
            .ToListAsync(cancellationToken);

        return new SavedPlacePage(
            ToItem(shortcuts.SingleOrDefault(p => p.Shortcut == PlaceShortcut.Home)),
            ToItem(shortcuts.SingleOrDefault(p => p.Shortcut == PlaceShortcut.Work)),
            [.. rows.Select(p => ToItem(p)!)],
            search, pager.Page, pager.PageCount, total);
    }

    public async Task<ServiceResult<SavedPlaceItem>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var place = await db.SavedPlaces.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        return place is null
            ? ServiceResult<SavedPlaceItem>.Fail(ServiceError.NotFound, "saved_error_not_found")
            : ServiceResult<SavedPlaceItem>.Ok(ToItem(place)!);
    }

    public async Task<ServiceResult<Guid>> CreateAsync(Guid userId, SavedPlaceInput input, CancellationToken cancellationToken = default)
    {
        var place = new SavedPlace { Id = input.SubmissionKey, UserId = userId, CreatedAt = time.GetUtcNow() };
        var problem = await FillAsync(place, input, cancellationToken);
        if (problem is not null)
        {
            return ServiceResult<Guid>.Invalid(problem.Value.Field, problem.Value.Key);
        }

        if (await FindSentAsync(place, cancellationToken) is { } sent)
        {
            if (IsSame(sent, place))
            {
                return ServiceResult<Guid>.Ok(sent.Id, "saved_added");
            }

            // The browser's Back button brought the old form again, and it was filled in for another place.
            place.Id = Guid.Empty;
        }

        if (await db.SavedPlaces.CountAsync(p => p.UserId == userId, cancellationToken) >= ISavedPlaceService.MaxPlaces)
        {
            return ServiceResult<Guid>.Fail(ServiceError.Conflict, "saved_error_too_many");
        }

        try
        {
            await SaveAsync(userId, place, input.Shortcut, isNew: true, cancellationToken);
        }
        catch (Exception error) when (SqlErrors.IsRace(error))
        {
            // Save was pressed twice, or another place became home or work at the same moment.
            db.ChangeTracker.Clear();
            if (await FindSentAsync(place, cancellationToken) is { } first && IsSame(first, place))
            {
                return ServiceResult<Guid>.Ok(first.Id, "saved_added");
            }

            return ServiceResult<Guid>.Fail(ServiceError.Conflict, "saved_error_changed");
        }

        return ServiceResult<Guid>.Ok(place.Id, "saved_added");
    }

    public async Task<ServiceResult> UpdateAsync(
        Guid userId, Guid id, SavedPlaceInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var place = await db.SavedPlaces.SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        if (place is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "saved_error_not_found");
        }

        var problem = await FillAsync(place, input, cancellationToken);
        if (problem is not null)
        {
            return ServiceResult.Invalid(problem.Value.Field, problem.Value.Key);
        }

        db.Entry(place).Property(p => p.RowVersion).OriginalValue = rowVersion;
        try
        {
            await SaveAsync(userId, place, input.Shortcut, isNew: false, cancellationToken);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || SqlErrors.IsDuplicate(error))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "saved_error_changed");
        }

        return ServiceResult.Ok("saved_changed");
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var place = await db.SavedPlaces.SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        if (place is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "saved_error_not_found");
        }

        db.Entry(place).Property(p => p.RowVersion).OriginalValue = rowVersion;
        db.SavedPlaces.Remove(place);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "saved_error_changed");
        }

        return ServiceResult.Ok("saved_deleted");
    }

    public async Task<IReadOnlyList<StationChoice>> ListStationsAsync(CancellationToken cancellationToken = default) =>
        await db.Stations.AsNoTracking().OrderBy(s => s.Line).ThenBy(s => s.Order)
            .Select(s => new StationChoice(s.Slug, s.Name, s.LineName)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MapSavedPlace>> ListForMapAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var rows = await db.SavedPlaces.AsNoTracking().Where(p => p.UserId == userId)
            .OrderByDescending(p => p.Shortcut != null).ThenByDescending(p => p.UpdatedAt)
            .Take(ISavedPlaceService.MaxPlaces)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(ToItem).Select(p => new MapSavedPlace(
            p!.MapId, p.Name, p.Kind, p.AreaName ?? "", p.Longitude, p.Latitude, FromDevice: false, Approx: false,
            p.Shortcut?.ToString().ToLowerInvariant()))];
    }

    public async Task<int> ImportAsync(
        Guid userId, IReadOnlyList<DevicePlace> places, DevicePlace? home, DevicePlace? work, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ImportOnceAsync(userId, places, home, work, cancellationToken);
        }
        catch (Exception error) when (SqlErrors.IsRace(error))
        {
            // The button was pressed twice. The second look finds what the first press saved.
            db.ChangeTracker.Clear();
            return await ImportOnceAsync(userId, places, home, work, cancellationToken);
        }
    }

    /// <summary>Reads and saves in one serializable transaction, so two presses cannot both add the same places.</summary>
    private async Task<int> ImportOnceAsync(
        Guid userId, IReadOnlyList<DevicePlace> places, DevicePlace? home, DevicePlace? work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var mine = await db.SavedPlaces.Where(p => p.UserId == userId).ToListAsync(cancellationToken);
        var wanted = places.Select(p => (Device: p, Shortcut: (PlaceShortcut?)null)).ToList();
        if (home is not null)
        {
            wanted.Add((home, PlaceShortcut.Home));
        }

        if (work is not null)
        {
            wanted.Add((work, PlaceShortcut.Work));
        }

        var added = 0;
        foreach (var (device, shortcut) in wanted)
        {
            if (mine.Count >= ISavedPlaceService.MaxPlaces)
            {
                break;
            }

            if (mine.Any(p => Same(p, device)))
            {
                continue;
            }

            var place = new SavedPlace { UserId = userId, CreatedAt = time.GetUtcNow() };
            var input = new SavedPlaceInput(device.Name, device.Area, device.Kind, device.Latitude, device.Longitude, null, null);
            if (await FillAsync(place, input, cancellationToken) is not null)
            {
                continue;
            }

            place.PlaceId = Clip(device.Id, 128);
            place.Shortcut = shortcut is not null && mine.All(p => p.Shortcut != shortcut) ? shortcut : null;
            db.SavedPlaces.Add(place);
            mine.Add(place);
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added;
    }

    /// <summary>Copies the input onto the row. Returns the field and text key of the first mistake, or null.</summary>
    private async Task<(string Field, string Key)?> FillAsync(SavedPlace place, SavedPlaceInput input, CancellationToken cancellationToken)
    {
        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > NameMax)
        {
            return ("Name", name.Length == 0 ? "form_error_required" : "saved_error_name_long");
        }

        var area = Clip(input.AreaName, NameMax);
        var kind = string.IsNullOrWhiteSpace(input.Kind) ? "pin" : input.Kind.Trim().ToLowerInvariant();
        if (kind.Length > KindMax || !kind.All(c => char.IsAsciiLetterLower(c) || c == '_'))
        {
            return ("Kind", "form_error_format");
        }

        var latitude = input.Latitude;
        var longitude = input.Longitude;
        if (latitude is null && longitude is null && !string.IsNullOrWhiteSpace(input.StationSlug))
        {
            var station = await db.Stations.AsNoTracking().Include(s => s.Area)
                .SingleOrDefaultAsync(s => s.Slug == input.StationSlug, cancellationToken);
            if (station is null)
            {
                return ("StationSlug", "form_error_format");
            }

            latitude = station.Location.Y;
            longitude = station.Location.X;
            area ??= station.Area?.Name;
            kind = kind == "pin" ? "station" : kind;
        }

        if (latitude is null || longitude is null)
        {
            return ("Latitude", "saved_error_spot");
        }

        if (latitude is < South or > North || longitude is < West or > East)
        {
            return ("Latitude", "saved_error_outside");
        }

        place.Name = name;
        place.AreaName = area;
        place.Kind = kind;
        place.Location = GeoShapes.Point(longitude.Value, latitude.Value);
        place.UpdatedAt = time.GetUtcNow();
        return null;
    }

    /// <summary>Home and work belong to one place each, so a new owner of the shortcut takes it from the old one.</summary>
    private async Task SaveAsync(Guid userId, SavedPlace place, PlaceShortcut? shortcut, bool isNew, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (shortcut is not null)
        {
            await db.SavedPlaces.Where(p => p.UserId == userId && p.Shortcut == shortcut && p.Id != place.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.Shortcut, (PlaceShortcut?)null), cancellationToken);
        }

        place.Shortcut = shortcut;
        if (isNew)
        {
            db.SavedPlaces.Add(place);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>The place this form made already, or null.</summary>
    private Task<SavedPlace?> FindSentAsync(SavedPlace place, CancellationToken cancellationToken) =>
        db.SavedPlaces.AsNoTracking().SingleOrDefaultAsync(p => p.Id == place.Id && p.UserId == place.UserId, cancellationToken);

    private static bool IsSame(SavedPlace a, SavedPlace b) =>
        a.Name == b.Name && a.Location.X == b.Location.X && a.Location.Y == b.Location.Y;

    private static bool Same(SavedPlace place, DevicePlace other) =>
        string.Equals(place.Name, other.Name.Trim(), StringComparison.OrdinalIgnoreCase)
        && Math.Abs(place.Location.Y - other.Latitude) < 0.0001 && Math.Abs(place.Location.X - other.Longitude) < 0.0001;

    private static string? Clip(string? text, int max)
    {
        text = text?.Trim();
        return string.IsNullOrEmpty(text) ? null : text.Length > max ? text[..max] : text;
    }

    private static SavedPlaceItem? ToItem(SavedPlace? p) => p is null ? null : new SavedPlaceItem(
        p.Id, p.Name, p.AreaName, p.Kind, p.PlaceId, p.Location.Y, p.Location.X, p.Shortcut, p.UpdatedAt, p.RowVersion);
}
