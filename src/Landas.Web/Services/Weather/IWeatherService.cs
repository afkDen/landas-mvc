using Landas.Web.Services.Geo;

namespace Landas.Web.Services.Weather;

public interface IWeatherService
{
    /// <summary>Rain over a cell. Never throws when the weather service is down: the answer then says nobody knows.</summary>
    Task<WeatherReport> GetAsync(MapCell cell, CancellationToken cancellationToken);
}
