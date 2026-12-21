using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Landas.Web.Services.Stations;

public class VenueService(ApplicationDbContext db, IAreaAccess access, IActivityLog activity, TimeProvider time) : IVenueService
{
    public const int PageSize = 10;

    public Task<bool> CanAddAsync(Guid userId, CancellationToken cancellationToken = default) =>
        access.CanActAsync(userId, StaffRole.Admin, null, cancellationToken);

    public async Task<VenueList> ListAsync(Guid userId, string? search, int page, CancellationToken cancellationToken = default)
    {
        var scope = await access.GetScopeAsync(userId, StaffRole.VenueManager, cancellationToken);
        var words = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var venues = db.Venues.AsNoTracking().Where(v => scope.Everywhere || scope.Codes.Contains(v.AreaCode!));
        if (words is not null)
        {
            venues = venues.Where(v => v.Name.Contains(words));
        }

        var pageCount = Math.Max(1, (int)Math.Ceiling(await venues.CountAsync(cancellationToken) / (double)PageSize));
        page = Math.Clamp(page, 1, pageCount);
        var rows = await venues.OrderBy(v => v.Name).ThenBy(v => v.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(v => new VenueRow(v.Id, v.Name, v.HoursOverride, v.Area!.Name))
            .ToListAsync(cancellationToken);
        return new VenueList(rows, words, page, pageCount);
    }

    public async Task<ServiceResult<VenueView>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return ServiceResult<VenueView>.Fail(found.Error, found.MessageKey!);
        }

        var venue = found.Value;
        return ServiceResult<VenueView>.Ok(new VenueView(
            venue.Id, venue.OsmRef, venue.Name, venue.HoursOverride, venue.AccessibleEntrance?.Y, venue.AccessibleEntrance?.X,
            venue.Area?.Name, venue.UpdatedAt, venue.RowVersion));
    }

    public async Task<ServiceResult<Guid>> CreateAsync(Guid userId, VenueInput input, CancellationToken cancellationToken = default)
    {
        if (!await CanAddAsync(userId, cancellationToken))
        {
            return ServiceResult<Guid>.Fail(ServiceError.Forbidden, "venue_error_area");
        }

        var venue = new Venue();
        var filled = await FillAsync(venue, userId, input, cancellationToken);
        if (!filled.Succeeded)
        {
            var (field, message) = filled.FieldErrors.First();
            return ServiceResult<Guid>.Invalid(field, message);
        }

        db.Venues.Add(venue);
        activity.Add(userId, StaffRole.Admin, "venue.add", $"venue:{venue.OsmRef}");
        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<Guid>.Ok(venue.Id, "venue_added");
    }

    public async Task<ServiceResult> UpdateAsync(
        Guid userId, Guid id, VenueInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        // Only an admin says which building on the map this is.
        var isAdmin = await CanAddAsync(userId, cancellationToken);
        var filled = await FillAsync(found.Value, userId, isAdmin ? input : input with { OsmRef = found.Value.OsmRef }, cancellationToken);
        return filled.Succeeded
            ? await SaveAsync(found.Value, userId, isAdmin, rowVersion, "venue.update", "venue_saved", cancellationToken)
            : filled;
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        if (!await CanAddAsync(userId, cancellationToken))
        {
            return ServiceResult.Fail(ServiceError.Forbidden, "venue_error_area");
        }

        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        db.Venues.Remove(found.Value);
        return await SaveAsync(found.Value, userId, isAdmin: true, rowVersion, "venue.delete", "venue_deleted", cancellationToken);
    }

    /// <summary>The building, if this person may act in its area.</summary>
    private async Task<ServiceResult<Venue>> FindAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var venue = await db.Venues.Include(v => v.Area).SingleOrDefaultAsync(v => v.Id == id, cancellationToken);
        if (venue is null)
        {
            return ServiceResult<Venue>.Fail(ServiceError.NotFound, "venue_error_gone");
        }

        return await access.CanActAsync(userId, StaffRole.VenueManager, venue.AreaCode, cancellationToken)
            ? ServiceResult<Venue>.Ok(venue)
            : ServiceResult<Venue>.Fail(ServiceError.Forbidden, "venue_error_area");
    }

    /// <summary>Checks the input and copies it to the row. The area comes from the entrance, never from the request.</summary>
    private async Task<ServiceResult> FillAsync(Venue venue, Guid userId, VenueInput input, CancellationToken cancellationToken)
    {
        if (await db.Venues.AnyAsync(v => v.OsmRef == input.OsmRef && v.Id != venue.Id, cancellationToken))
        {
            return ServiceResult.Invalid(nameof(input.OsmRef), "venue_error_taken");
        }

        if (!MapCell.IsInPhilippines(input.Latitude, input.Longitude))
        {
            return ServiceResult.Invalid(nameof(input.Latitude), "venue_error_outside");
        }

        var entrance = GeoShapes.Point(input.Longitude, input.Latitude);
        var areaCode = await FindAreaCodeAsync(entrance, cancellationToken);
        if (areaCode is null || !await access.CanActAsync(userId, StaffRole.VenueManager, areaCode, cancellationToken))
        {
            return ServiceResult.Invalid(nameof(input.Latitude), "venue_error_outside");
        }

        venue.OsmRef = input.OsmRef;
        venue.Name = input.Name.Trim();
        venue.HoursOverride = string.IsNullOrWhiteSpace(input.Hours) ? null : input.Hours.Trim();
        venue.AccessibleEntrance = entrance;
        venue.AreaCode = areaCode;
        venue.UpdatedById = userId;
        venue.UpdatedAt = time.GetUtcNow();
        return ServiceResult.Ok();
    }

    /// <summary>The smallest known area around a point.</summary>
    private Task<string?> FindAreaCodeAsync(Point point, CancellationToken cancellationToken) =>
        db.Areas.Where(a => a.Boundary != null && a.Boundary.Intersects(point))
            .OrderBy(a => a.Boundary!.Area)
            .Select(a => (string?)a.Code)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<ServiceResult> SaveAsync(
        Venue venue, Guid userId, bool isAdmin, byte[] rowVersion, string action, string message, CancellationToken cancellationToken)
    {
        // The row must still be the one the person saw on the page.
        db.Entry(venue).Property(v => v.RowVersion).OriginalValue = rowVersion;
        activity.Add(userId, isAdmin ? StaffRole.Admin : StaffRole.VenueManager, action, $"venue:{venue.OsmRef}");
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
}
