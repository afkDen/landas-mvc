using Landas.Web.Services.Display;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Landas.Web.Localization;

/// <summary>Sets up English and Filipino for pages, forms, dates and numbers. Called from Program.cs.</summary>
public static class LocalizationRegistration
{
    public static readonly string[] Cultures = ["en-PH", "fil-PH"];

    public static IServiceCollection AddLandasLocalization(this IServiceCollection services)
    {
        services.AddSingleton<TranslationFiles>();
        services.AddSingleton<IStringLocalizer, JsonStringLocalizer>();
        services.AddSingleton<IStringLocalizerFactory, JsonStringLocalizerFactory>();

        services.AddControllersWithViews().AddDataAnnotationsLocalization();
        services.AddSingleton<IConfigureOptions<MvcOptions>, LocalizedMvcOptions>();

        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.SetDefaultCulture(Cultures[0]).AddSupportedCultures(Cultures).AddSupportedUICultures(Cultures);
            options.RequestCultureProviders =
            [
                new CookieRequestCultureProvider { CookieName = LanguageCookie.Name },
                new AcceptLanguageHeaderRequestCultureProvider(),
            ];
        });

        return services;
    }

    public static IApplicationBuilder UseLandasLocalization(this IApplicationBuilder app) => app.UseRequestLocalization();

    /// <summary>Messages for a value that could not be read, such as letters in a number box.</summary>
    private sealed class LocalizedMvcOptions(IStringLocalizer text) : IConfigureOptions<MvcOptions>
    {
        public void Configure(MvcOptions options)
        {
            options.ModelMetadataDetailsProviders.Add(new DefaultValidationMessages());

            var messages = options.ModelBindingMessageProvider;
            messages.SetValueMustNotBeNullAccessor(_ => text["form_error_required"]);
            messages.SetMissingBindRequiredValueAccessor(_ => text["form_error_required"]);
            messages.SetMissingKeyOrValueAccessor(() => text["form_error_required"]);
            messages.SetValueMustBeANumberAccessor(_ => text["form_error_number"]);
            messages.SetNonPropertyValueMustBeANumberAccessor(() => text["form_error_number"]);
            messages.SetValueIsInvalidAccessor(_ => text["form_error_format"]);
            messages.SetAttemptedValueIsInvalidAccessor((_, _) => text["form_error_format"]);
            messages.SetUnknownValueIsInvalidAccessor(_ => text["form_error_format"]);
            messages.SetNonPropertyAttemptedValueIsInvalidAccessor(_ => text["form_error_format"]);
            messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => text["form_error_format"]);
        }
    }
}
