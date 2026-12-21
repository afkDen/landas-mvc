using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Walkers;

/// <summary>What a person fills in for their own set of needs.</summary>
public record WalkingProfileInput(string Name, WalkingBase Base, MissingDataChoice MissingData, WalkingLimits Limits);

/// <summary>A set of needs a person made.</summary>
public record WalkingProfileItem(
    Guid Id,
    string Name,
    WalkingBase Base,
    MissingDataChoice MissingData,
    WalkingLimits Limits,
    bool IsActive,
    DateTimeOffset UpdatedAt,
    byte[] RowVersion);

/// <summary>Which needs a person uses now: their own set, or else one of the ready-made ones.</summary>
public record NeedsOverview(WalkingBase Base, WalkingProfileItem? Active, IReadOnlyList<WalkingProfileItem> Own);

/// <summary>The limits the way the map reads them.</summary>
public record MapLimits(int? MaxInclinePermille, int? MinWidthCm, int? MaxKerbMm, bool StairsAllowed, double SpeedMps);

/// <summary>A person's own set of needs the way the map reads it. <see cref="Id"/> starts with "custom:".</summary>
public record MapNeeds(string Id, string Name, string Base, string MissingData, MapLimits Limits);

/// <summary>The needs in use for the map: the name of a ready-made set, and the person's own set when one is on.</summary>
public record ActiveNeeds(string Base, MapNeeds? Own);

/// <summary>A set of needs found on a phone, kept when its owner says yes.</summary>
public record DeviceNeeds(string DeviceId, string Name, WalkingBase Base, MissingDataChoice MissingData, WalkingLimits Limits);

/// <summary>A person's walking needs. Health information: every call is for one person only.</summary>
public interface IWalkingProfileService
{
    public const int MaxProfiles = 10;
    public const int NameMax = 32;

    Task<NeedsOverview> GetOverviewAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<ServiceResult<WalkingProfileItem>> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);

    Task<ServiceResult<Guid>> CreateAsync(Guid userId, WalkingProfileInput input, CancellationToken cancellationToken = default);

    Task<ServiceResult> UpdateAsync(Guid userId, Guid id, WalkingProfileInput input, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Deleting the set in use puts the Standard needs back.</summary>
    Task<ServiceResult> DeleteAsync(Guid userId, Guid id, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>Makes one of the person's own sets the one in use.</summary>
    Task<ServiceResult> UseAsync(Guid userId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Switches to a ready-made set. Their own sets are kept but no longer in use.</summary>
    Task<ServiceResult> UseReadyMadeAsync(Guid userId, WalkingBase walkingBase, CancellationToken cancellationToken = default);

    /// <summary>What the map plans with.</summary>
    Task<ActiveNeeds> GetForMapAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds sets kept on a phone. A name already in use is skipped. When <paramref name="activeDeviceId"/> names an added
    /// set and nothing else is in use, it becomes the one in use. Returns how many were added.
    /// </summary>
    Task<int> ImportAsync(Guid userId, IReadOnlyList<DeviceNeeds> sets, string? activeDeviceId, CancellationToken cancellationToken = default);
}
