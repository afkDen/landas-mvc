using Landas.Web.Services.Geo;

namespace Landas.Web.Services.Reports;

/// <summary>Registers reports, answers, photos and moderation.</summary>
public static class ReportsRegistration
{
    public static IServiceCollection AddLandasReports(this IServiceCollection services)
    {
        services.AddScoped<IAreaFinder, AreaFinder>();
        services.AddScoped<ReportStatusChanger>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IReportVoteService, ReportVoteService>();
        services.AddScoped<IReportPhotoService, ReportPhotoService>();
        services.AddScoped<IModerationService, ModerationService>();
        services.AddScoped<IReportExpiry, ReportExpiry>();
        services.AddSingleton<PhotoLimit>();
        services.AddSingleton<IPhotoCleaner, PhotoCleaner>();
        services.AddHostedService<ReportExpiryJob>();
        return services;
    }
}
