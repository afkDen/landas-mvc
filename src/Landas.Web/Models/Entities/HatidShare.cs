namespace Landas.Web.Models.Entities;

/// <summary>
/// A live walk shared through a link. Everything about the place is encrypted on the phone; the key is only in the
/// link, so the server cannot read it. Only the latest position is kept.
/// </summary>
public class HatidShare
{
    /// <summary>Random id, 22 letters. Upper and lower case differ.</summary>
    public string Id { get; set; } = "";
    public Guid OwnerId { get; set; }
    public ApplicationUser? Owner { get; set; }

    /// <summary>Hash of the token the walker's phone uses to send updates.</summary>
    public string WriteTokenHash { get; set; } = "";
    public string? Ciphertext { get; set; }
    public string? Iv { get; set; }
    public string? RouteCiphertext { get; set; }
    public string? NameCiphertext { get; set; }
    public int LastSequence { get; set; }

    /// <summary>Short hashes of the browsers that opened the link, at most 20.</summary>
    public List<string> Viewers { get; set; } = [];
    public DateTimeOffset? DeadlineAt { get; set; }
    public int GraceSeconds { get; set; } = 900;
    public DateTimeOffset? SnoozeUntil { get; set; }

    /// <summary>When the phone said it stopped moving. No position.</summary>
    public DateTimeOffset? StillSince { get; set; }

    /// <summary>Last sign of life from the phone.</summary>
    public DateTimeOffset? BeatAt { get; set; }
    public DateTimeOffset? CheckInAskedAt { get; set; }
    public DateTimeOffset? StopToldAt { get; set; }
    public DateTimeOffset? OverdueToldAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>At most 12 hours after the start.</summary>
    public DateTimeOffset ExpiresAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<HatidSubscriber> Subscribers { get; set; } = [];
}
