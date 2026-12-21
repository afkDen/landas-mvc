namespace Landas.Web.Models.Entities;

public enum FacilityKind
{
    Elevator,
    Escalator,
    Ramp,
    Toilet
}

public enum FacilityStatus
{
    Unknown,
    Working,
    OutOfOrder
}

public enum FacilitySource
{
    Walker,
    VenueManager
}

/// <summary>An elevator, escalator, ramp or toilet in a station, and whether it works.</summary>
public class Facility
{
    public Guid Id { get; set; }
    public Guid StationId { get; set; }
    public Station? Station { get; set; }

    /// <summary>Stable id, such as "mrt3-north-avenue/elevator-1".</summary>
    public string Key { get; set; } = "";
    public FacilityKind Kind { get; set; }

    /// <summary>Where it is, such as "Northbound side", when known.</summary>
    public string? Label { get; set; }
    public FacilityStatus Status { get; set; }
    public DateTimeOffset? PlannedFrom { get; set; }
    public DateTimeOffset? PlannedUntil { get; set; }

    /// <summary>Who said it last. Null while nobody has.</summary>
    public FacilitySource? Source { get; set; }

    /// <summary>Who said it, for limits, the data export and account deletion. Never shown: it would say where a walker has been.</summary>
    public Guid? UpdatedById { get; set; }
    public ApplicationUser? UpdatedBy { get; set; }

    /// <summary>When the status was last said. Older than 24 hours reads as unknown.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
