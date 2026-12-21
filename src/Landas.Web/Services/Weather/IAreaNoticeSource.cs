using Landas.Web.Services.Geo;

namespace Landas.Web.Services.Weather;

/// <summary>What people have said about an area: an active weather notice and the floods they reported.</summary>
public interface IAreaNoticeSource
{
    Task<AreaNotices> GetAsync(MapCell cell, CancellationToken cancellationToken);
}

public sealed record AreaNotices(WeatherOverride? Override, IReadOnlyList<FloodSpot> Floods)
{
    public static readonly AreaNotices None = new(null, []);
}

/// <summary>Used until weather notices and reports are stored: there is nothing to add to the reading.</summary>
public sealed class NoAreaNotices : IAreaNoticeSource
{
    public Task<AreaNotices> GetAsync(MapCell cell, CancellationToken cancellationToken) => Task.FromResult(AreaNotices.None);
}
