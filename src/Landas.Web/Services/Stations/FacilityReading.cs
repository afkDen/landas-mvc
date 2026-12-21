using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Stations;

/// <summary>What a stored status means today.</summary>
public enum FacilityState
{
    Unknown,

    /// <summary>Somebody said something once, but too long ago to trust.</summary>
    NotCheckedToday,
    Working,
    NotWorking,
    ClosedForRepairs
}

/// <summary>Reads a facility's status. News lasts one day; planned repairs count for as long as they were planned.</summary>
public static class FacilityReading
{
    public static readonly TimeSpan NewsLasts = TimeSpan.FromHours(24);

    public static FacilityState Read(
        FacilityStatus status, DateTimeOffset? updatedAt, DateTimeOffset? plannedFrom, DateTimeOffset? plannedUntil, DateTimeOffset now)
    {
        if (plannedFrom <= now && now < plannedUntil)
        {
            return FacilityState.ClosedForRepairs;
        }

        if (updatedAt is not { } said || status is not (FacilityStatus.Working or FacilityStatus.OutOfOrder))
        {
            return FacilityState.Unknown;
        }

        if (now - said > NewsLasts)
        {
            return FacilityState.NotCheckedToday;
        }

        return status == FacilityStatus.Working ? FacilityState.Working : FacilityState.NotWorking;
    }
}
