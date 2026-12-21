using Landas.Web.Services.Reports;
using NetTopologySuite.Geometries;

namespace Landas.Web.Models.Entities;

public enum ReportStatus
{
    /// <summary>A live temporary problem.</summary>
    Open,

    /// <summary>A live temporary problem from a new account, waiting for one more person.</summary>
    Unconfirmed,

    /// <summary>Hidden until a moderator looks at it.</summary>
    Held,

    /// <summary>A permanent problem waiting for two people or a moderator.</summary>
    Pending,

    /// <summary>Confirmed.</summary>
    Verified,

    /// <summary>People said it is gone.</summary>
    Cleared,

    /// <summary>A moderator refused it.</summary>
    Rejected,

    /// <summary>The same problem as another report.</summary>
    Merged
}

/// <summary>A problem on a street, reported by a walker.</summary>
public class Report
{
    private Point _location = null!;

    public Guid Id { get; set; }

    /// <summary>Null after the reporter deletes their account.</summary>
    public Guid? ReporterId { get; set; }
    public ApplicationUser? Reporter { get; set; }
    public string KindCode { get; set; } = "";
    public ProblemKind? Kind { get; set; }

    /// <summary>Copied from the kind when the report is made.</summary>
    public ProblemTier Tier { get; set; }
    public ReportStatus Status { get; set; }

    /// <summary>The exact spot, for its reporter and for staff only. Public queries use <see cref="PublicLocation"/>.</summary>
    public Point Location
    {
        get => _location;
        set
        {
            _location = value;
            PublicLocation = ReportRules.ToPublicPoint(value);
        }
    }

    /// <summary>
    /// The spot everyone may know, rounded to about 20 m. Every public filter, sort and distance uses it: searching on the
    /// exact spot would give it away to someone who searches again and again from slightly different places.
    /// </summary>
    public Point PublicLocation { get; private set; } = null!;

    /// <summary>The city the spot is in, set by the service when the spot is saved.</summary>
    public string? AreaCode { get; set; }
    public Area? Area { get; set; }

    /// <summary>The street part ("w914968159:5-6"), when the map screen knows it.</summary>
    public string? StreetKey { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>When a temporary problem stops being live.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? MergedIntoId { get; set; }
    public Report? MergedInto { get; set; }

    /// <summary>The reporter was trusted when they sent it, so closing it needs two people.</summary>
    public bool TrustedOrigin { get; set; }

    /// <summary>It changed since the reporter last opened their reports.</summary>
    public bool HasUnseenUpdate { get; set; }

    /// <summary>Set by the phone so a report sent twice is stored once.</summary>
    public Guid? SubmissionKey { get; set; }
    public bool IsDemo { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<ReportVote> Votes { get; set; } = [];
    public ReportPhoto? Photo { get; set; }
    public Repair? Repair { get; set; }
}
