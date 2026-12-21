namespace Landas.Web.Services.Admin;

/// <summary>Registers what the admin pages need.</summary>
public static class AdminRegistration
{
    public static IServiceCollection AddLandasAdmin(this IServiceCollection services)
    {
        services.AddScoped<AdminCheck>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<IAreaService, AreaService>();
        services.AddScoped<IProblemKindService, ProblemKindService>();
        services.AddScoped<IActivityHistory, ActivityHistory>();
        return services;
    }
}
