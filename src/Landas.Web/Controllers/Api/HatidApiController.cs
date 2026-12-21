using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Hatid;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers.Api;

/// <summary>Live sharing. The walker's phone writes here; anyone with the link reads one share by its id.</summary>
[ApiController]
[Authorize]
[Route("api/hatid")]
public class HatidApiController(IHatidService hatid, ICurrentUser currentUser, IStringLocalizer text) : ControllerBase
{
    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Start(StartHatidRequest request, CancellationToken cancellationToken)
    {
        var result = await hatid.StartAsync(currentUser.RequireId(), request, cancellationToken);
        return result.Succeeded ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result, text);
    }

    /// <summary>Answers 409 with the current number when a newer position is already stored.</summary>
    [HttpPut("{id}/pos")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Position(string id, HatidPositionRequest request, CancellationToken cancellationToken)
    {
        var result = await hatid.SavePositionAsync(currentUser.RequireId(), id, request, cancellationToken);
        return result is { Succeeded: true, Value.Stale: true } ? Conflict(result.Value) : Answer(result);
    }

    [HttpPost("{id}/heartbeat")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Beat(string id, HatidBeatRequest request, CancellationToken cancellationToken) =>
        Answer(await hatid.SaveBeatAsync(currentUser.RequireId(), id, request, cancellationToken));

    [HttpPost("{id}/checkin")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> CheckIn(string id, HatidAnswerRequest request, CancellationToken cancellationToken) =>
        Answer(await hatid.AnswerAsync(currentUser.RequireId(), id, request, cancellationToken));

    [HttpDelete("{id}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> End(string id, EndHatidRequest request, CancellationToken cancellationToken)
    {
        var reason = request.Reason == "arrived" ? HatidEndReason.Arrived : HatidEndReason.Stopped;
        var result = await hatid.EndAsync(currentUser.RequireId(), id, reason, cancellationToken);
        return result.Succeeded ? Ok(new { Ended = true }) : this.ToProblem(result, text);
    }

    /// <summary>Stops every share of the account. Answers with a count, never a list.</summary>
    [HttpDelete("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> EndAll(CancellationToken cancellationToken) =>
        Ok(new { Ended = await hatid.EndAllAsync(currentUser.RequireId(), cancellationToken) });

    [AllowAnonymous]
    [HttpGet("{id}")]
    [EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> View(
        string id, [FromHeader(Name = "X-Hatid-Viewer")] string? viewer, CancellationToken cancellationToken)
    {
        var result = await hatid.ViewAsync(id, viewer, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToProblem(result, text);
        }

        return result.Value.Ended is { } ended ? Ok(new { Ended = ended }) : Ok(result.Value.Live);
    }

    private IActionResult Answer(ServiceResult<HatidWalkerView> result) =>
        result.Succeeded ? Ok(result.Value) : this.ToProblem(result, text);
}
