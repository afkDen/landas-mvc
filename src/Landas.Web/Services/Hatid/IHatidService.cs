using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Hatid;

/// <summary>
/// Live sharing of one walk through a link. Positions arrive encrypted and the key is only in the link, so nothing
/// here can read where anyone is. An unknown share and one that is not yours give the same answer.
/// </summary>
public interface IHatidService
{
    Task<ServiceResult<HatidStarted>> StartAsync(Guid ownerId, StartHatidRequest request, CancellationToken cancellationToken = default);

    /// <summary>Replaces the last position. An older or repeated one changes nothing.</summary>
    Task<ServiceResult<HatidWalkerView>> SavePositionAsync(Guid ownerId, string id, HatidPositionRequest request, CancellationToken cancellationToken = default);

    /// <summary>A sign of life when the phone has no new position.</summary>
    Task<ServiceResult<HatidWalkerView>> SaveBeatAsync(Guid ownerId, string id, HatidBeatRequest request, CancellationToken cancellationToken = default);

    /// <summary>The walker's answer to "Are you OK?".</summary>
    Task<ServiceResult<HatidWalkerView>> AnswerAsync(Guid ownerId, string id, HatidAnswerRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes the share and leaves a note of how it ended. Needs only the account, so a lost phone's share can be stopped.</summary>
    Task<ServiceResult> EndAsync(Guid ownerId, string id, HatidEndReason reason, CancellationToken cancellationToken = default);

    /// <summary>Stops every share of this account and says how many there were.</summary>
    Task<int> EndAllAsync(Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>What a person with the link may see.</summary>
    /// <param name="viewer">A random id the browser made up, used only to count how many opened the link.</param>
    Task<ServiceResult<HatidLink>> ViewAsync(string id, string? viewer, CancellationToken cancellationToken = default);

    /// <summary>Deletes shares that ran out of time and notes older than a day.</summary>
    Task RemoveExpiredAsync(CancellationToken cancellationToken = default);
}
