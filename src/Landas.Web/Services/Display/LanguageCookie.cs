using Microsoft.AspNetCore.Localization;

namespace Landas.Web.Services.Display;

/// <summary>Keeps the chosen language ("en" or "fil") in a cookie for one year.</summary>
public static class LanguageCookie
{
    public const string Name = "landas.language";

    public static void Save(HttpResponse response, string language)
    {
        var culture = new RequestCulture(language == "fil" ? "fil-PH" : "en-PH");
        response.Cookies.Append(Name, CookieRequestCultureProvider.MakeCookieValue(culture), DisplaySettings.CookieOptions());
    }
}
