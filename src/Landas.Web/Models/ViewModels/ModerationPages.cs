using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;

namespace Landas.Web.Models.ViewModels;

public enum TrustBand
{
    New,
    Known,
    Trusted
}

/// <summary>
/// The person who sent a report, as moderators see them. The name is different on every report, so a moderator judges
/// the report and not the person.
/// </summary>
public record ReporterAlias(string? Code, TrustBand Band);

public record WaitingReport(
    Guid Id, ProblemKind Kind, ReportStatus Status, string? AreaName, double Latitude, double Longitude, string? Note,
    double StillThere, double Cleared, ReporterAlias Reporter, bool IsDemo);

public record WaitingPhoto(Guid Id, ProblemKind Kind, int Width, int Height, ReporterAlias Reporter, bool IsDemo);

/// <summary>A photo people flagged. It is hidden once enough of them did.</summary>
public record FlaggedPhoto(
    Guid Id, ProblemKind Kind, int Width, int Height, bool IsHidden, int People, IReadOnlyList<PhotoFlagReason> Reasons);

public record PairSide(Guid Id, ReportStatus Status, double StillThere, bool HasPhoto, ReporterAlias Reporter);

/// <summary>Two reports of one kind close together, maybe the same problem.</summary>
public record ReportPair(ProblemKind Kind, int MetersApart, PairSide A, PairSide B);

public record WaitingReportsPage(IReadOnlyList<WaitingReport> Reports, PagerPage Pager);

public record WaitingPhotosPage(IReadOnlyList<FlaggedPhoto> Flagged, IReadOnlyList<WaitingPhoto> Waiting, PagerPage Pager);

public class ApprovePhotoForm
{
    [Range(typeof(bool), "true", "true", ErrorMessage = "report_check_confirm_error")]
    public bool Checked { get; set; }
}

/// <summary>Which of two reports stays. The other one joins it.</summary>
public class MergeForm
{
    [Required]
    public Guid? FirstId { get; set; }

    [Required]
    public Guid? SecondId { get; set; }

    [Required]
    public Guid? KeepId { get; set; }

    public bool IsValidChoice => FirstId != SecondId && (KeepId == FirstId || KeepId == SecondId);
    public Guid? JoinId => KeepId == FirstId ? SecondId : FirstId;
}
