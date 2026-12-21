namespace Landas.Web.Models.Entities;

public enum StreetCheckKind
{
    /// <summary>A helper's answers.</summary>
    Check,

    /// <summary>A moderator's choice between two different answers.</summary>
    Decision
}

/// <summary>One person's answers about one street. A person answers each street once.</summary>
public class StreetCheck
{
    public Guid Id { get; set; }
    public Guid StreetTaskId { get; set; }
    public StreetTask? StreetTask { get; set; }
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public StreetCheckKind Kind { get; set; }

    /// <summary>Question id to answer id, such as "sidewalk" to "one_side". Stored as JSON.</summary>
    public Dictionary<string, string> Answers { get; set; } = [];

    /// <summary>Set by the phone so answers sent twice are stored once.</summary>
    public Guid? ClientId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
