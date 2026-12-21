using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Reports;

/// <summary>A stored picture, ready to send.</summary>
/// <param name="IsPublic">Everyone may see it. Otherwise only its reporter and the moderators of the area.</param>
public sealed record PhotoFile(byte[] Content, string ContentType, bool IsPublic);

public interface IReportPhotoService
{
    /// <summary>The picture, or null when it does not exist or this person may not see it.</summary>
    Task<PhotoFile?> GetAsync(Guid photoId, Guid? viewerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that someone thinks a photo should not be shown. Enough flags hide it until a moderator decides. It
    /// answers the same way for every photo, so it cannot be used to find out what others did.
    /// </summary>
    Task<ServiceResult> FlagAsync(Guid userId, Guid photoId, PhotoFlagReason reason, CancellationToken cancellationToken = default);
}
