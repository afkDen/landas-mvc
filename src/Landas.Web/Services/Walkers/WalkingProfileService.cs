using System.Data;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Services.Walkers;

public class WalkingProfileService(ApplicationDbContext db, IStringLocalizer text, TimeProvider time) : IWalkingProfileService
{
    public async Task<NeedsOverview> GetOverviewAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var own = await db.WalkingProfiles.AsNoTracking().Where(p => p.UserId == userId)
            .OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var items = own.Select(ToItem).ToList();
        return new NeedsOverview(await ReadyMadeInUseAsync(userId, cancellationToken), items.FirstOrDefault(p => p.IsActive), items);
    }

    public async Task<ServiceResult<WalkingProfileItem>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await db.WalkingProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        return profile is null
            ? ServiceResult<WalkingProfileItem>.Fail(ServiceError.NotFound, "needs_error_not_found")
            : ServiceResult<WalkingProfileItem>.Ok(ToItem(profile));
    }

    public async Task<ServiceResult<Guid>> CreateAsync(Guid userId, WalkingProfileInput input, CancellationToken cancellationToken = default)
    {
        if (await db.WalkingProfiles.CountAsync(p => p.UserId == userId, cancellationToken) >= IWalkingProfileService.MaxProfiles)
        {
            return ServiceResult<Guid>.Fail(ServiceError.Conflict, "needs_error_too_many");
        }

        var profile = new WalkingProfile { UserId = userId, CreatedAt = time.GetUtcNow() };
        var problem = await FillAsync(profile, input, cancellationToken);
        if (problem is not null)
        {
            return ServiceResult<Guid>.Invalid(problem.Value.Field, problem.Value.Key);
        }

        // A set that was just made is a set the person wants to use.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SwitchOffAsync(userId, except: null, cancellationToken);
        profile.IsActive = true;
        db.WalkingProfiles.Add(profile);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (SqlErrors.IsDuplicate(error))
        {
            // Another set was switched on at the same moment, for example by pressing "Save" twice.
            return ServiceResult<Guid>.Fail(ServiceError.Conflict, "needs_error_changed");
        }

        await transaction.CommitAsync(cancellationToken);
        return ServiceResult<Guid>.Ok(profile.Id, "needs_added");
    }

    public async Task<ServiceResult> UpdateAsync(
        Guid userId, Guid id, WalkingProfileInput input, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var profile = await db.WalkingProfiles.SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        if (profile is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "needs_error_not_found");
        }

        var problem = await FillAsync(profile, input, cancellationToken);
        if (problem is not null)
        {
            return ServiceResult.Invalid(problem.Value.Field, problem.Value.Key);
        }

        db.Entry(profile).Property(p => p.RowVersion).OriginalValue = rowVersion;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "needs_error_changed");
        }

        return ServiceResult.Ok("needs_changed");
    }

    public async Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var profile = await db.WalkingProfiles.SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);
        if (profile is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "needs_error_not_found");
        }

        db.Entry(profile).Property(p => p.RowVersion).OriginalValue = rowVersion;
        db.WalkingProfiles.Remove(profile);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "needs_error_changed");
        }

        if (profile.IsActive)
        {
            await SetReadyMadeAsync(userId, WalkingBase.Standard, cancellationToken);
        }

        return ServiceResult.Ok("needs_deleted");
    }

    public async Task<ServiceResult> UseAsync(Guid userId, Guid id, CancellationToken cancellationToken = default)
    {
        if (!await db.WalkingProfiles.AnyAsync(p => p.Id == id && p.UserId == userId, cancellationToken))
        {
            return ServiceResult.Fail(ServiceError.NotFound, "needs_error_not_found");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SwitchOffAsync(userId, except: id, cancellationToken);
        await db.WalkingProfiles.Where(p => p.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsActive, true), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ServiceResult.Ok("needs_in_use");
    }

    public async Task<ServiceResult> UseReadyMadeAsync(Guid userId, WalkingBase walkingBase, CancellationToken cancellationToken = default)
    {
        if (!WalkingStandards.All.Contains(walkingBase))
        {
            return ServiceResult.Fail(ServiceError.Invalid, "form_error_format");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SwitchOffAsync(userId, except: null, cancellationToken);
        await SetReadyMadeAsync(userId, walkingBase, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ServiceResult.Ok("needs_in_use");
    }

    public async Task<ActiveNeeds> GetForMapAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var active = await db.WalkingProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId && p.IsActive, cancellationToken);
        var readyMade = await ReadyMadeInUseAsync(userId, cancellationToken);
        if (active is null)
        {
            return new ActiveNeeds(WalkingStandards.WireName(readyMade), null);
        }

        var l = active.Limits();
        return new ActiveNeeds(WalkingStandards.WireName(active.Base), new MapNeeds(
            $"custom:{active.Id}", active.Name, WalkingStandards.WireName(active.Base),
            active.MissingData.ToString().ToLowerInvariant(),
            new MapLimits(l.MaxInclinePermille, l.MinWidthCm, l.MaxKerbMm, l.StairsAllowed, l.SpeedMps)));
    }

    public async Task<int> ImportAsync(
        Guid userId, IReadOnlyList<DeviceNeeds> sets, string? activeDeviceId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ImportOnceAsync(userId, sets, activeDeviceId, cancellationToken);
        }
        catch (Exception error) when (SqlErrors.IsRace(error))
        {
            // The button was pressed twice. The second look finds what the first press saved.
            db.ChangeTracker.Clear();
            return await ImportOnceAsync(userId, sets, activeDeviceId, cancellationToken);
        }
    }

    /// <summary>Reads and saves in one serializable transaction, so two presses cannot both add the same needs.</summary>
    private async Task<int> ImportOnceAsync(
        Guid userId, IReadOnlyList<DeviceNeeds> sets, string? activeDeviceId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var mine = await db.WalkingProfiles.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(cancellationToken);
        var added = new List<(WalkingProfile Profile, string DeviceId)>();
        foreach (var device in sets)
        {
            if (mine.Count >= IWalkingProfileService.MaxProfiles)
            {
                break;
            }

            var profile = new WalkingProfile { UserId = userId, CreatedAt = time.GetUtcNow() };
            var input = new WalkingProfileInput(device.Name, device.Base, device.MissingData, device.Limits);
            if (await FillAsync(profile, input, cancellationToken, mine) is not null)
            {
                continue;
            }

            db.WalkingProfiles.Add(profile);
            mine.Add(profile);
            added.Add((profile, device.DeviceId));
        }

        var inUse = added.FirstOrDefault(a => a.DeviceId == activeDeviceId).Profile;
        if (inUse is not null && !await db.WalkingProfiles.AnyAsync(p => p.UserId == userId && p.IsActive, cancellationToken))
        {
            inUse.IsActive = true;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added.Count;
    }

    /// <summary>Checks the input and copies it onto the row. Returns the field and text key of the first mistake, or null.</summary>
    private async Task<(string Field, string Key)?> FillAsync(
        WalkingProfile profile, WalkingProfileInput input, CancellationToken cancellationToken, List<WalkingProfile>? others = null)
    {
        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            return ("Name", "form_error_required");
        }

        if (name.Length > IWalkingProfileService.NameMax)
        {
            return ("Name", "needs_error_name_long");
        }

        if (await NameTakenAsync(profile, name, others, cancellationToken))
        {
            return ("Name", "needs_duplicate");
        }

        var l = input.Limits;
        if (l.MaxInclinePermille is < 0 or > 1000) return ("RiseCm", "needs_error_range");
        if (l.MinWidthCm is < 1 or > 1000) return ("WidthCm", "needs_error_range");
        if (l.MaxKerbMm is < 0 or > 1000) return ("KerbCm", "needs_error_range");
        if (double.IsNaN(l.SpeedMps) || l.SpeedMps < WalkingStandards.MinSpeed || l.SpeedMps > WalkingStandards.MaxSpeed)
        {
            return ("SpeedMps", "needs_error_range");
        }

        if (!Enum.IsDefined(input.Base) || !Enum.IsDefined(input.MissingData))
        {
            return ("Base", "form_error_format");
        }

        profile.Name = name;
        profile.Base = input.Base;
        profile.MissingData = input.MissingData;
        profile.MaxInclinePermille = l.MaxInclinePermille;
        profile.MinWidthCm = l.MinWidthCm;
        profile.MaxKerbMm = l.MaxKerbMm;
        profile.StairsAllowed = l.StairsAllowed;
        profile.SpeedMps = l.SpeedMps;
        profile.UpdatedAt = time.GetUtcNow();
        return null;
    }

    /// <summary>A name must be new among the person's own sets, and must not be the name of a ready-made one.</summary>
    private async Task<bool> NameTakenAsync(WalkingProfile profile, string name, List<WalkingProfile>? others, CancellationToken cancellationToken)
    {
        if (WalkingStandards.All.Any(b => string.Equals(text[WalkingStandards.NameKey(b)].Value, name, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (others is not null)
        {
            return others.Any(p => p.Id != profile.Id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        var lower = name.ToLower();
        return await db.WalkingProfiles.AnyAsync(
            p => p.UserId == profile.UserId && p.Id != profile.Id && p.Name.ToLower() == lower, cancellationToken);
    }

    /// <summary>At most one set is in use, so the one that was is switched off first, in the same transaction.</summary>
    private Task SwitchOffAsync(Guid userId, Guid? except, CancellationToken cancellationToken) =>
        db.WalkingProfiles.Where(p => p.UserId == userId && p.IsActive && p.Id != except)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsActive, false), cancellationToken);

    private async Task SetReadyMadeAsync(Guid userId, WalkingBase walkingBase, CancellationToken cancellationToken)
    {
        var setting = await db.UserSettings.SingleOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        if (setting is null)
        {
            setting = new UserSetting { UserId = userId };
            db.UserSettings.Add(setting);
        }

        setting.WalkingBase = walkingBase;
        setting.UpdatedAt = time.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (SqlErrors.IsDuplicate(error))
        {
            // The button was pressed twice and the first press made the row a moment ago.
            db.Entry(setting).State = EntityState.Detached;
            await db.UserSettings.Where(s => s.UserId == userId).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.WalkingBase, walkingBase)
                .SetProperty(s => s.UpdatedAt, setting.UpdatedAt), cancellationToken);
        }
    }

    private async Task<WalkingBase> ReadyMadeInUseAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.UserSettings.AsNoTracking().Where(s => s.UserId == userId)
            .Select(s => s.WalkingBase).SingleOrDefaultAsync(cancellationToken);

    private static WalkingProfileItem ToItem(WalkingProfile p) =>
        new(p.Id, p.Name, p.Base, p.MissingData, p.Limits(), p.IsActive, p.UpdatedAt, p.RowVersion);
}

internal static class WalkingProfileLimits
{
    public static WalkingLimits Limits(this WalkingProfile p) =>
        new(p.MaxInclinePermille, p.MinWidthCm, p.MaxKerbMm, p.StairsAllowed, p.SpeedMps);
}
