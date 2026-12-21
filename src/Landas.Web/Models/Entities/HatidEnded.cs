namespace Landas.Web.Models.Entities;

public enum HatidEndReason
{
    Arrived,
    Stopped,
    Expired
}

/// <summary>
/// How a shared walk ended, kept for 24 hours so the link can say so. It holds no person, position or route.
/// </summary>
public class HatidEnded
{
    public string Id { get; set; } = "";
    public HatidEndReason Reason { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public string? NameCiphertext { get; set; }
    public DateTimeOffset PurgeAt { get; set; }
}
