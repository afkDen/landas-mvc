namespace Landas.Web.Services.Mapathons;

/// <summary>Reads the published list of how well each city is checked.</summary>
public interface ICoverageService
{
    /// <summary>The list, or null when it cannot be loaded right now. The answer is kept for a few hours.</summary>
    Task<CoverageIndex?> GetAsync(CancellationToken cancellationToken = default);
}
