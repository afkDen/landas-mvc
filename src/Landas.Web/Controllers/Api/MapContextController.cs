using Landas.Web.Services.Map;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Controllers.Api;

/// <summary>
/// What a map page tells the map screens, for a page that opened from the phone's own copy and is online again.
/// </summary>
[ApiController]
[Route("api/map/context")]
public class MapContextController(IMapContextBuilder context) : ControllerBase
{
    [HttpGet]
    public Task<MapContext> Get(CancellationToken cancellationToken) => context.BuildAsync(HttpContext, cancellationToken);
}
