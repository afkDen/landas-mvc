namespace Landas.Web.Services.Stations;

/// <summary>Registers station status and buildings.</summary>
public static class StationsRegistration
{
    public static IServiceCollection AddLandasStations(this IServiceCollection services)
    {
        services.AddScoped<IStationService, StationService>();
        services.AddScoped<IVenueService, VenueService>();
        return services;
    }
}
