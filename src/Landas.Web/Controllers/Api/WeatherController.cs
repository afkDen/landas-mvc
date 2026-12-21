using Landas.Web.Services.Geo;
using Landas.Web.Services.Security;
using Landas.Web.Services.Weather;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Controllers.Api;

/// <summary>Rain for the part of the map a walker is looking at.</summary>
[ApiController]
[Route("api/weather")]
public class WeatherController(IWeatherService weather) : ControllerBase
{
    /// <param name="cell">A square of the coarse map grid, such as "145_1209".</param>
    [HttpGet, EnableRateLimiting(RateLimits.Read)]
    public async Task<ActionResult<WeatherReport>> Get(string? cell, CancellationToken cancellationToken)
    {
        if (MapCell.Parse(cell) is not { } square)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The cell is not a part of the Philippine map.");
        }

        return await weather.GetAsync(square, cancellationToken);
    }
}
