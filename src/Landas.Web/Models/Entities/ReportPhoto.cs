namespace Landas.Web.Models.Entities;

public enum PhotoStatus
{
    Pending,
    Approved,
    Rejected
}

/// <summary>The photo of a report. Only approved photos that are not hidden may be shown to everyone.</summary>
public class ReportPhoto
{
    public const int MaxBytes = 300 * 1024;

    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Report? Report { get; set; }

    /// <summary>
    /// Who sent the picture. Not always the reporter, because a photo can come with a second report of the same problem.
    /// </summary>
    public Guid? UploadedById { get; set; }
    public ApplicationUser? UploadedBy { get; set; }

    /// <summary>The picture itself. Leave it out of list queries with a projection.</summary>
    public byte[] Content { get; set; } = [];

    /// <summary>"image/jpeg" or "image/webp".</summary>
    public string ContentType { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public PhotoStatus Status { get; set; }

    /// <summary>Hidden because enough people flagged it. A moderator decides next.</summary>
    public DateTimeOffset? HiddenAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<PhotoFlag> Flags { get; set; } = [];
}
