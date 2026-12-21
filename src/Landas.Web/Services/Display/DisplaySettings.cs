namespace Landas.Web.Services.Display;

/// <summary>
/// How a person wants LANDAS to look. Saved in a cookie as "theme.text.contrast.motion", for example
/// "dark.large.normal.on", so the server can draw the first page right. js/theme.js reads the same cookie.
/// </summary>
public record DisplaySettings(string Theme = "auto", string Text = "regular", bool HighContrast = false, bool Motion = true)
{
    public const string CookieName = "landas.display";

    public static readonly string[] Themes = ["auto", "light", "dark", "night"];
    public static readonly string[] TextSizes = ["regular", "large", "double"];

    /// <summary>Reads the cookie. A missing or changed cookie gives the usual look, never an error.</summary>
    public static DisplaySettings FromCookie(string? cookie)
    {
        var parts = cookie?.Split('.') ?? [];
        if (parts.Length != 4 || !Themes.Contains(parts[0]) || !TextSizes.Contains(parts[1]))
        {
            return new DisplaySettings();
        }

        return new DisplaySettings(parts[0], parts[1], parts[2] == "high", parts[3] != "off");
    }

    public string ToCookie() => $"{Theme}.{Text}.{(HighContrast ? "high" : "normal")}.{(Motion ? "on" : "off")}";

    public void Save(HttpResponse response) => response.Cookies.Append(CookieName, ToCookie(), CookieOptions());

    /// <summary>Not HttpOnly: js/theme.js reads it before the page is drawn. It holds no personal data.</summary>
    public static CookieOptions CookieOptions() => new()
    {
        MaxAge = TimeSpan.FromDays(365),
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
    };
}
