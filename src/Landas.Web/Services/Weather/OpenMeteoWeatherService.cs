using System.Globalization;
using System.Text.Json;
using Landas.Web.Services.Geo;
using Microsoft.Extensions.Caching.Memory;

namespace Landas.Web.Services.Weather;

/// <summary>
/// Rain from Open-Meteo (data CC BY 4.0). It is asked about the middle of a cell about 11 km wide, never about a
/// person's position. A reading is kept for 15 minutes and may stand in for up to 3 hours while the service is down.
/// </summary>
public sealed class OpenMeteoWeatherService(
    IHttpClientFactory clients,
    IMemoryCache cache,
    IAreaNoticeSource notices,
    TimeProvider time,
    ILogger<OpenMeteoWeatherService> logger) : IWeatherService
{
    public const string ClientName = "open-meteo";

    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Usable = TimeSpan.FromHours(3);

    /// <summary>After a failure the service is left alone for a while, so walkers do not wait for it one by one.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    public async Task<WeatherReport> GetAsync(MapCell cell, CancellationToken cancellationToken)
    {
        var said = await notices.GetAsync(cell, cancellationToken);
        var reading = await ReadAsync(cell, cancellationToken);
        return WeatherReport.From(cell.Id, reading, said);
    }

    private async Task<WeatherReading?> ReadAsync(MapCell cell, CancellationToken cancellationToken)
    {
        var key = $"weather:{cell.Id}";
        var now = time.GetUtcNow();
        var kept = cache.Get<Kept>(key);
        if (kept is null || now >= kept.AskAgainAt)
        {
            var asked = await AskAsync(cell, cancellationToken);
            kept = asked is null ? new Kept(kept?.Reading, now + RetryAfter) : new Kept(asked, now + Fresh);
            cache.Set(key, kept, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Usable });
        }

        return kept.Reading is { } reading && now - reading.ObservedAt < Usable ? reading : null;
    }

    private async Task<WeatherReading?> AskAsync(MapCell cell, CancellationToken cancellationToken)
    {
        var query = string.Create(CultureInfo.InvariantCulture,
            $"v1/forecast?latitude={cell.Latitude}&longitude={cell.Longitude}&current=precipitation,weather_code&timeformat=unixtime");
        try
        {
            using var client = clients.CreateClient(ClientName);
            var answer = await client.GetFromJsonAsync<JsonElement>(query, cancellationToken);
            var reading = WeatherReading.FromOpenMeteo(answer);
            if (reading is null)
            {
                logger.LogWarning("The weather service sent an answer that could not be read.");
            }

            return reading;
        }
        catch (Exception error) when (error is HttpRequestException or JsonException
            || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The kind of failure only: no cell, no address.
            logger.LogWarning("The weather service could not be reached ({Failure}).", error.GetType().Name);
            return null;
        }
    }

    private sealed record Kept(WeatherReading? Reading, DateTimeOffset AskAgainAt);
}
