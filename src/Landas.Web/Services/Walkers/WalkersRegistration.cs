namespace Landas.Web.Services.Walkers;

/// <summary>Registers the services for saved places and walking needs.</summary>
public static class WalkersRegistration
{
    public static IServiceCollection AddLandasWalkers(this IServiceCollection services)
    {
        services.AddScoped<ISavedPlaceService, SavedPlaceService>();
        services.AddScoped<IWalkingProfileService, WalkingProfileService>();
        return services;
    }
}
