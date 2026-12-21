using Landas.Web.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Data;

/// <summary>Registers the database and prepares it when the app starts.</summary>
public static class DataRegistration
{
    public static IServiceCollection AddLandasData(this IServiceCollection services)
    {
        services.AddDbContext<ApplicationDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
            options.UseSqlServer(connectionString, sql => sql.UseNetTopologySuite());
        });
        services.AddDatabaseDeveloperPageExceptionFilter();
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<DemoSeeder>();
        return services;
    }

    /// <summary>
    /// Creates and fills the database in Development, or anywhere when the app is started with <c>--seed</c>.
    /// Returns true when the app was started only to seed and should stop.
    /// </summary>
    public static async Task<bool> PrepareDatabaseAsync(this WebApplication app, string[] args)
    {
        var seedOnly = args.Contains("--seed");
        if (!seedOnly && !app.Environment.IsDevelopment())
        {
            return false;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
        if (app.Environment.IsDevelopment())
        {
            await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedAsync();
        }

        return seedOnly;
    }
}
