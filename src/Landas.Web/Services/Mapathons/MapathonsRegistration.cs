namespace Landas.Web.Services.Mapathons;

/// <summary>Registers mapathons, street checks, the coverage list and the Help out page's problem list.</summary>
public static class MapathonsRegistration
{
    public static IServiceCollection AddLandasMapathons(this IServiceCollection services)
    {
        services.AddScoped<MapathonAccess>();
        services.AddScoped<IMapathonService, MapathonService>();
        services.AddScoped<IStreetCheckService, StreetCheckService>();
        services.AddScoped<IMapathonResultsService, MapathonResultsService>();
        services.AddScoped<IReportedProblems, ReportedProblems>();

        services.AddMemoryCache();
        services.AddOptions<CoverageOptions>().BindConfiguration("Coverage");
        services.AddHttpClient<ICoverageService, CoverageService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
        });
        return services;
    }
}
