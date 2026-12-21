namespace Landas.Web.Models.Entities;

public enum ProblemTier
{
    /// <summary>Goes away by itself, such as a flood. Reports expire.</summary>
    Temporary,

    /// <summary>Stays until repaired, such as a missing curb ramp. Needs confirmation.</summary>
    Permanent
}

/// <summary>A kind of problem people can report. Admins may edit the list, so its words are stored here.</summary>
public class ProblemKind
{
    /// <summary>Stable id used by the map screens, such as "blocked_sidewalk".</summary>
    public string Code { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameFil { get; set; } = "";
    public string HintEn { get; set; } = "";
    public string HintFil { get; set; } = "";
    public string Icon { get; set; } = "";
    public ProblemTier Tier { get; set; }

    /// <summary>How long a temporary problem stays live after it was seen. Null for permanent ones.</summary>
    public int? LifespanHours { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}
