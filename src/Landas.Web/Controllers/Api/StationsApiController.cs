using System.ComponentModel.DataAnnotations;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Security;
using Landas.Web.Services.Stations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers.Api;

/// <summary>A walker's "working" or "out_of_order".</summary>
public class FacilitySaysRequest
{
    [Required, RegularExpression(@"^(working|out_of_order)\z")]
    public string Status { get; set; } = "";
}

/// <summary>Whether a station's elevators and other things work, for the station screen on the map.</summary>
[ApiController]
[Route("api/stations/{slug}")]
public class StationsApiController(IStationService stations, ICurrentUser currentUser, IStringLocalizer text) : ControllerBase
{
    [HttpGet("status")]
    [EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Status(string slug, CancellationToken cancellationToken)
    {
        var facilities = await stations.GetStatusAsync(slug, cancellationToken);
        return facilities is null ? NotFound() : Ok(new { Facilities = facilities, CanReport = true });
    }

    [Authorize]
    [HttpPost("facilities/{facility}/report")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Report(
        string slug, string facility, FacilitySaysRequest request, CancellationToken cancellationToken)
    {
        var result = await stations.SayAsync(
            currentUser.RequireId(), slug, facility, request.Status == "working", cancellationToken);
        return result.Succeeded ? NoContent() : this.ToProblem(result, text);
    }
}
