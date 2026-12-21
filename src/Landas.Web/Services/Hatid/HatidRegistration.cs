namespace Landas.Web.Services.Hatid;

/// <summary>Registers live sharing.</summary>
public static class HatidRegistration
{
    public static IServiceCollection AddLandasHatid(this IServiceCollection services)
    {
        services.AddScoped<IHatidService, HatidService>();
        services.AddHostedService<HatidSweep>();
        return services;
    }
}
