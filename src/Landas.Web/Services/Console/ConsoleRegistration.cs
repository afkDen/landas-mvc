namespace Landas.Web.Services.Console;

/// <summary>Registers what the console for city officers needs.</summary>
public static class ConsoleRegistration
{
    public static IServiceCollection AddLandasConsole(this IServiceCollection services)
    {
        services.AddScoped<IConsoleAreas, ConsoleAreas>();
        services.AddScoped<IBarrierService, BarrierService>();
        services.AddScoped<IRepairService, RepairService>();
        services.AddScoped<IRepairOutcome, RepairOutcome>();
        services.AddScoped<IBusyAreaService, BusyAreaService>();
        services.AddScoped<IEvidenceService, EvidenceService>();
        services.AddScoped<NearestStation>();
        return services;
    }
}
