using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Activity;
using Landas.Web.Services.Admin;
using Landas.Web.Services.Console;
using Landas.Web.Services.Hatid;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Security;
using Landas.Web.Services.Stations;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Landas.Web.Services;

/// <summary>Registers accounts, request safety and the services every feature shares.</summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddLandasServices(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IAreaAccess, AreaAccess>();
        services.AddScoped<IRoleGrantService, RoleGrantService>();
        services.AddScoped<IActivityLog, ActivityLogWriter>();
        services.AddLandasAdmin();
        services.AddLandasConsole();
        services.AddLandasHatid();
        services.AddLandasMapathons();
        services.AddLandasReports();
        services.AddLandasStations();
        services.AddLandasWalkers();

        // Every POST needs the antiforgery token, also when an action forgets its attribute.
        services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "RequestVerificationToken";
            options.Cookie.SecurePolicy = SecureCookies(environment);
        });
        services.AddRouting(options => options.LowercaseUrls = true);
        services.AddProblemDetails();
        return services;
    }

    public static IServiceCollection AddLandasAccounts(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
            {
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
                options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789_";

                // A long password beats a short one with symbols, and is easier to remember.
                options.Password.RequiredLength = 10;
                options.Password.RequiredUniqueChars = 5;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders()
            .AddUserValidator<UserNameValidator>();

        // Signing in without typing a username needs a passkey that is stored on the device.
        services.Configure<IdentityPasskeyOptions>(options =>
        {
            options.ServerDomain = configuration["Passkeys:Domain"];
            options.ResidentKeyRequirement = "required";
            options.UserVerificationRequirement = "required";
        });

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/account/login";
            options.AccessDeniedPath = "/error/403";
            options.Cookie.Name = "landas_session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = SecureCookies(environment);
            options.ExpireTimeSpan = TimeSpan.FromDays(30);
            options.Events.OnValidatePrincipal = CheckSessionAsync;
        });

        // Looks the account up on every request, so a new password, a removed role or a deleted account counts at once.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        services.AddMemoryCache();
        services.AddSingleton<SignInTries>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IAccountDataService, AccountDataService>();
        services.AddScoped<IRecoveryCodeService, RecoveryCodeService>();
        services.AddScoped<IPasskeyService, PasskeyService>();
        return services;
    }

    /// <summary>
    /// Limits tries per person or address. The numbers are in <c>appsettings.json</c> under <c>RateLimits</c>.
    /// </summary>
    public static IServiceCollection AddLandasRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            AddWindow(RateLimits.SignIn, TimeSpan.FromMinutes(5), RateLimits.AddressOf);
            AddWindow(RateLimits.Register, TimeSpan.FromMinutes(10), RateLimits.AddressOf);
            AddWindow(RateLimits.PasswordCheck, TimeSpan.FromMinutes(10), RateLimits.PersonOf);
            AddWindow(RateLimits.Write, TimeSpan.FromMinutes(1), RateLimits.PersonOf);
            AddWindow(RateLimits.Read, TimeSpan.FromMinutes(1), RateLimits.AddressOf);
            options.OnRejected = RateLimits.ExplainAsync;

            void AddWindow(string policy, TimeSpan window, Func<HttpContext, string> countedBy)
            {
                var permits = configuration.GetValue<int>($"RateLimits:{policy}");
                options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                    countedBy(context),
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window }));
            }
        });
        return services;
    }

    private static async Task CheckSessionAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);

        // The cookie itself stays as it was. A fresh one with every answer could arrive after signing out and undo it.
        context.ShouldRenew = false;
    }

    /// <summary>Development also runs on plain http://localhost, where a secure cookie would be refused.</summary>
    private static CookieSecurePolicy SecureCookies(IHostEnvironment environment) =>
        environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
}
