namespace Landas.Web.Services.Map;

public interface IMapContextBuilder
{
    /// <summary>Builds the context for the current visit and sets the antiforgery cookie that goes with its token.</summary>
    Task<MapContext> BuildAsync(HttpContext http, CancellationToken cancellationToken);
}
