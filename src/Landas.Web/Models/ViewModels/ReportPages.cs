using Landas.Web.Models.Entities;
using Landas.Web.Services.Reports;

namespace Landas.Web.Models.ViewModels;

public enum ReportFilterState
{
    /// <summary>Everything on the map now.</summary>
    Active,
    Confirmed,

    /// <summary>On the map, waiting for people nearby.</summary>
    Unchecked,
    Ended
}

/// <summary>The search of the report list, read from the address.</summary>
public class ReportFilter
{
    public string? Kind { get; set; }
    public string? Area { get; set; }
    public ReportFilterState State { get; set; }

    /// <summary>Shows only reports around this spot, nearest first.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int Page { get; set; } = 1;

    public bool HasSpot => Latitude is not null && Longitude is not null;
}

/// <summary>One line of the public report list.</summary>
public record ReportRow(Guid Id, ProblemKind Kind, PublicReportState State, string? AreaName, bool IsDemo);

public record ReportListPage(
    ReportFilter Filter, IReadOnlyList<ReportRow> Reports, IReadOnlyList<ProblemKind> Kinds, IReadOnlyList<Area> Areas, PagerPage Pager);

/// <summary>One report as this visitor may see it.</summary>
public class ReportDetails
{
    public Guid Id { get; init; }

    /// <summary>Set when this report joined another one. The page then opens that one.</summary>
    public Guid? MovedToId { get; init; }
    public ProblemKind Kind { get; init; } = null!;
    public ProblemTier Tier { get; init; }
    public ReportStatus Status { get; init; }

    /// <summary>Null while only the reporter may see it.</summary>
    public PublicReportState? State { get; init; }

    /// <summary>Someone else said "still there".</summary>
    public bool IsSeenByOthers { get; init; }

    /// <summary>A moderator approved it, or enough people did.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Rounded for everyone but the reporter.</summary>
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string? AreaName { get; init; }
    public bool IsDemo { get; init; }

    /// <summary>A photo this visitor may see.</summary>
    public ReportPhotoView? Photo { get; init; }

    /// <summary>The visitor sent this report, or a pin that joined it. They cannot answer for it.</summary>
    public bool IsYours { get; init; }

    /// <summary>The visitor's last answer.</summary>
    public VoteKind? YourAnswer { get; init; }

    /// <summary>The rest is filled in for the reporter only.</summary>
    public bool IsReporter { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDelete { get; init; }
    public string? Note { get; init; }
    public DateTimeOffset? SentAt { get; init; }

    public bool IsLive => State is not (null or PublicReportState.Ended);
}

public record ReportPhotoView(Guid Id, int Width, int Height, PhotoStatus Status);

public enum MyReportState
{
    Review,
    Live,
    Checking,
    Confirmed,
    Ended,
    Declined
}

/// <summary>One line of My reports.</summary>
/// <param name="ShownId">The report to open: the other one when this pin joined it.</param>
public record MyReportRow(
    Guid Id, Guid ShownId, ProblemKind Kind, MyReportState State, PhotoStatus? Photo, DateTimeOffset SentAt, bool HasUpdate, bool IsDemo)
{
    public bool HasJoined => Id != ShownId;
}

public record MyReportsPage(IReadOnlyList<MyReportRow> Reports, PagerPage Pager);

/// <summary>What the Delete page asks about.</summary>
public record ReportToDelete(Guid Id, ProblemKind Kind, byte[] RowVersion);

/// <summary>"Is it still there?", with where the person stands. The browser fills in the position.</summary>
public class ReportAnswerForm
{
    public VoteKind? Answer { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}
