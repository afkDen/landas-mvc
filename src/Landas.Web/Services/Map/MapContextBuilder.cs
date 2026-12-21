using Landas.Web.Localization;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Display;
using Landas.Web.Services.Walkers;
using Microsoft.AspNetCore.Antiforgery;

namespace Landas.Web.Services.Map;

/// <inheritdoc />
public sealed class MapContextBuilder(
    ICurrentUser walker, IWalkingProfileService needs, ISavedPlaceService places, IAntiforgery antiforgery) : IMapContextBuilder
{
    public async Task<MapContext> BuildAsync(HttpContext http, CancellationToken cancellationToken)
    {
        return new MapContext(
            walker.IsSignedIn ? new MapUser(walker.UserName ?? "") : null,
            TranslationFiles.IsFilipino ? "fil" : "en",
            DisplaySettings.FromCookie(http.Request.Cookies[DisplaySettings.CookieName]).Theme,
            walker.Id is { } id ? await needs.GetForMapAsync(id, cancellationToken) : null,
            walker.Id is { } owner ? await places.ListForMapAsync(owner, cancellationToken) : [],
            antiforgery.GetAndStoreTokens(http).RequestToken ?? "");
    }
}
