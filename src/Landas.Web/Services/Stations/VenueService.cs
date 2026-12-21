using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Landas.Web.Services.Geo;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Stations;

public class VenueService(
    ApplicationDbContext db, IAreaAccess access, IAreaFinder areaFinder, IActivityLog activity, TimeProvider time) : IVenueService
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

        var pager = PagerPage.For(page, await venues.CountAsync(cancellationToken), PageSize);
        var rows = await venues.OrderBy(v => v.Name).ThenBy(v => v.Id)
            .Skip((pager.Page - 1) * PageSize).Take(PageSize)
            .Select(v => new VenueRow(v.Id, v.Name, v.HoursOverride, v.Area!.Name))
            .ToListAsync(cancellationToken);
        return new VenueList(rows, words, pager.Page, pager.PageCount);
    }

    public async Task<ServiceResult<VenueView>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(userId, id, cancellationToken);
        if (!found.Succeeded)
        {
            return ServiceResult<VenueView>.From(found);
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
            return ServiceResult<Guid>.From(filled);
        }

        db.Venues.Add(venue);
        activity.Add(userId, StaffRole.Admin, "venue.add", $"venue:{venue.OsmRef}");
        var saved = await SaveAsync("venue_added", cancellationToken);
        return saved.Succeeded ? ServiceResult<Guid>.Ok(venue.Id, saved.MessageKey) : ServiceResult<Guid>.From(saved);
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
        if (!filled.Succeeded)
        {
            return filled;
        }

        db.Entry(found.Value).Property(v => v.RowVersion).OriginalValue = rowVersion;
        activity.Add(userId, isAdmin ? StaffRole.Admin : StaffRole.VenueManager, "venue.update", $"venue:{found.Value.OsmRef}");
        return await SaveAsync("venue_saved", cancellationToken);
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

        db.Entry(found.Value).Property(v => v.RowVersion).OriginalValue = rowVersion;
        db.Venues.Remove(found.Value);
        activity.Add(userId, StaffRole.Admin, "venue.delete", $"venue:{found.Value.OsmRef}");
        return await SaveAsync("venue_deleted", cancellationToken);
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

        var areaCode = await areaFinder.FindCodeAsync(input.Latitude, input.Longitude, cancellationToken);
        if (areaCode is null || !await access.CanActAsync(userId, StaffRole.VenueManager, areaCode, cancellationToken))
        {
            return ServiceResult.Invalid(nameof(input.Latitude), "venue_error_outside");
        }

        venue.OsmRef = input.OsmRef;
        venue.Name = input.Name.Trim();
        venue.HoursOverride = string.IsNullOrWhiteSpace(input.Hours) ? null : input.Hours.Trim();
        venue.AccessibleEntrance = GeoShapes.Point(input.Longitude, input.Latitude);
        venue.AreaCode = areaCode;
        venue.UpdatedById = userId;
        venue.UpdatedAt = time.GetUtcNow();
        return ServiceResult.Ok();
    }

    private async Task<ServiceResult> SaveAsync(string message, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ServiceResult.Ok(message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "venue_error_changed");
        }
        catch (DbUpdateException error) when (SqlErrors.IsDuplicate(error))
        {
            // Two people added the same building at the same moment, or one person pressed the button twice.
            return ServiceResult.Invalid(nameof(VenueInput.OsmRef), "venue_error_taken");
        }
    }
}
