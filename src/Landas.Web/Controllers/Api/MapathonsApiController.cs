using Landas.Web.Services.Accounts;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Controllers.Api;

/// <summary>JSON for the map: one mapathon and where each of its streets stands.</summary>
[ApiController]
[Route("api/mapathons")]
public class MapathonsApiController(IMapathonService mapathons, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>
    /// The area as a box, and the streets by key, so the map can draw them from the walking data. Street status is
    /// open, one, agreed, disputed or resolved. <c>mine</c> is true for streets the signed-in person already checked.
    /// Nobody else's answers or names are in it.
    /// </summary>
    [HttpGet("{id:guid}")]
    [EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var mapathon = await mapathons.GetAsync(id, currentUser.Id, cancellationToken);
        if (mapathon is null)
        {
            return NotFound();
        }

        var box = mapathon.Boundary.EnvelopeInternal;
        return Ok(new
        {
            mapathon.Id,
            mapathon.Name,
            Bbox = new[] { box.MinX, box.MinY, box.MaxX, box.MaxY },
            mapathon.EndsAt,
            Ended = mapathon.IsEnded,
            Organizer = mapathon.CanManage,
            SignedIn = currentUser.IsSignedIn,
            Tasks = mapathon.Streets.Select(s => new { s.Id, s.Key, s.Status, Mine = s.CheckedByMe })
        });
    }
}
