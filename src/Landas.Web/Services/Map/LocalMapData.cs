using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Landas.Web.Services.Map;

/// <summary>Where a copy of the map data may lie on this computer. Set under <c>MapData</c> in the configuration.</summary>
public class MapDataOptions
{
    /// <summary>
    /// A full path, or a name that is looked for in the content root and beside <c>Landas.sln</c>. Empty turns it off.
    /// </summary>
    public string Folder { get; set; } = "map-data";
}

/// <summary>
/// The copy of the map data that came with the app, made by <c>scripts/cut-map-data.mjs</c>. It is looked for once, when
/// the app starts. Without it the map screens read the published data.
/// </summary>
public class LocalMapData
{
    /// <summary>The address of the copy. The map screens know the same one (client/src/map/data-url.ts).</summary>
    public const string Address = "/map-data";

    public LocalMapData(IOptions<MapDataOptions> options, IHostEnvironment environment)
    {
        Folder = Find(options.Value.Folder.Trim(), environment.ContentRootPath);
    }

    /// <summary>The full path of the copy, or null when there is none.</summary>
    public string? Folder { get; }

    private static string? Find(string folder, string contentRoot)
    {
        if (folder.Length == 0)
        {
            return null;
        }

        var places = new List<string> { contentRoot };
        for (var parent = new DirectoryInfo(contentRoot).Parent; parent is not null; parent = parent.Parent)
        {
            if (File.Exists(Path.Combine(parent.FullName, "Landas.sln")))
            {
                places.Add(parent.FullName);
                break;
            }
        }

        // A full path stays as it is: Path.Combine then ignores the first part.
        return places.Select(place => Path.GetFullPath(Path.Combine(place, folder))).FirstOrDefault(IsMapData);
    }

    private static bool IsMapData(string folder)
    {
        try
        {
            using var pointer = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "latest.json")));
            return pointer.RootElement.GetProperty("format").GetString() == "landas-latest";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }
}

public static partial class LocalMapDataFiles
{
    /// <summary>
    /// Serves the copy at <see cref="LocalMapData.Address"/>, also in parts. The file provider never answers with a file
    /// outside the folder.
    /// </summary>
    public static void UseLocalMapData(this WebApplication app)
    {
        if (app.Services.GetRequiredService<LocalMapData>().Folder is not { } folder)
        {
            return;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = LocalMapData.Address,
            FileProvider = new PhysicalFileProvider(folder),
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                VersionFolder().IsMatch(file.Context.Request.Path) ? "public, max-age=31536000, immutable" : "no-cache"
        });
    }

    /// <summary>The files of a version never change, because new data gets a new folder.</summary>
    [GeneratedRegex("^" + LocalMapData.Address + @"/data/v\d+/")]
    private static partial Regex VersionFolder();
}
