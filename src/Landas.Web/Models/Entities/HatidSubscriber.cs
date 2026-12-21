namespace Landas.Web.Models.Entities;

public enum HatidSubscriberRole
{
    /// <summary>Told about stops, lateness and arrival.</summary>
    Contact,

    /// <summary>Asked to check in.</summary>
    Walker
}

/// <summary>A browser that gets messages about one shared walk.</summary>
public class HatidSubscriber
{
    public Guid Id { get; set; }
    public string ShareId { get; set; } = "";
    public HatidShare? Share { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public HatidSubscriberRole Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
