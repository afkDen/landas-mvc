using Landas.Web.Services.Weather;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Landas.Web.Services.Map;

public static class MapRegistration
{
    /// <summary>
    /// Services behind the map screens. Register an <see cref="IAreaNoticeSource"/> before this call to
    /// replace the empty one.
    /// </summary>
    public static IServiceCollection AddLandasMap(this IServiceCollection services)
    {
        services.AddOptions<MapDataOptions>().BindConfiguration("MapData");
        services.AddSingleton<LocalMapData>();
        services.TryAddScoped<IAreaNoticeSource, NoAreaNotices>();
        services.AddScoped<IMapContextBuilder, MapContextBuilder>();
        services.AddMemoryCache();
        services.AddHttpClient(OpenMeteoWeatherService.ClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.open-meteo.com/");
            client.Timeout = TimeSpan.FromSeconds(4);
        });
        services.AddScoped<IWeatherService, OpenMeteoWeatherService>();
        return services;
    }
}
