using System.Text.Json;
using Landas.Web.Services.Map;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Landas.Web.Services.Mapathons;

/// <summary>Where the published map data lives. Set under <c>Coverage</c> in the configuration.</summary>
public class CoverageOptions
{
    /// <summary>The folder that holds <c>latest.json</c>, without a closing slash. Empty turns the page off.</summary>
    public string DataRoot { get; set; } = "";
}

/// <summary>
/// Fetches <c>coverage.json</c> from the published data. <c>latest.json</c> names the folder of the current version; a
/// <c>coverage.json</c> next to it is used when there is no such pointer. The list is cached; a failure is remembered
/// for a minute so a down server is not asked on every page view.
/// When the map data came with the app (<see cref="LocalMapData"/>), the list is read from that folder instead.
/// </summary>
public class CoverageService(
    HttpClient http, IMemoryCache cache, IOptions<CoverageOptions> options, LocalMapData localMap, ILogger<CoverageService> logger) : ICoverageService
{
    private const string CacheKey = "coverage-index";
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(6), RetryAfter = TimeSpan.FromMinutes(1);

    public async Task<CoverageIndex?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out CoverageIndex? known))
        {
            return known;
        }

        var index = await LoadAsync(cancellationToken);
        if (index is not null || !cancellationToken.IsCancellationRequested)
        {
            cache.Set(CacheKey, index, index is null ? RetryAfter : KeepFor);
        }

        return index;
    }

    private async Task<CoverageIndex?> LoadAsync(CancellationToken cancellationToken)
    {
        var root = localMap.Folder ?? options.Value.DataRoot.Trim().TrimEnd('/');
        if (root.Length == 0)
        {
            return null;
        }

        try
        {
            var address = await FindFileAsync(root, cancellationToken);
            return CoverageIndex.Parse(await ReadAsync(address, cancellationToken));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or TaskCanceledException or FormatException or JsonException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("The coverage list could not be loaded: {Reason}", exception.Message);
            }

            return null;
        }
    }

    private Task<string> ReadAsync(string address, CancellationToken cancellationToken) => localMap.Folder is null
        ? http.GetStringAsync(address, cancellationToken)
        : File.ReadAllTextAsync(address, cancellationToken);

    /// <summary>The versioned folder named by <c>latest.json</c>, else the data root itself.</summary>
    private async Task<string> FindFileAsync(string root, CancellationToken cancellationToken)
    {
        try
        {
            using var pointer = JsonDocument.Parse(await ReadAsync($"{root}/latest.json", cancellationToken));
            if (pointer.RootElement.GetProperty("format").GetString() == "landas-latest"
                && pointer.RootElement.GetProperty("path").GetString() is { Length: > 0 } folder
                && !folder.Contains(".."))
            {
                return $"{root}/{folder.Trim('/')}/coverage.json";
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // No pointer: the file sits right in the data root.
        }

        return $"{root}/coverage.json";
    }
}
