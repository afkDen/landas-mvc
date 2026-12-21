using Landas.Web.Localization;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Display;
using Microsoft.AspNetCore.Antiforgery;

namespace Landas.Web.Services.Map;

/// <inheritdoc />
public sealed class MapContextBuilder(ICurrentUser walker, IWalkerChoices choices, IAntiforgery antiforgery) : IMapContextBuilder
{
    public async Task<MapContext> BuildAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var own = walker.Id is { } userId ? await choices.GetAsync(userId, cancellationToken) : WalkerChoices.None;
        return new MapContext(
            walker.IsSignedIn ? new MapUser(walker.UserName ?? "") : null,
            TranslationFiles.IsFilipino ? "fil" : "en",
            DisplaySettings.FromCookie(http.Request.Cookies[DisplaySettings.CookieName]).Theme,
            own.Needs,
            own.SavedPlaces,
            antiforgery.GetAndStoreTokens(http).RequestToken ?? "");
    }
}
