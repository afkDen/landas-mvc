using System.Text.Json;
using System.Text.Json.Serialization;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Geo;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Data.Seed;

/// <summary>
/// Adds the rows every LANDAS database needs: roles, problem kinds, areas and stations. It only adds what is missing,
/// so it can run again and never overwrites what staff changed.
/// </summary>
public class DatabaseSeeder(ApplicationDbContext db, RoleManager<ApplicationRole> roles)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync();
        await SeedProblemKindsAsync(cancellationToken);
        await SeedAreasAsync(cancellationToken);
        await SeedStationsAsync(cancellationToken);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var name in Enum.GetNames<StaffRole>())
        {
            if (!await roles.RoleExistsAsync(name))
            {
                await roles.CreateAsync(new ApplicationRole { Name = name });
            }
        }
    }

    private async Task SeedProblemKindsAsync(CancellationToken cancellationToken)
    {
        var kinds = await ReadAsync<ProblemKind>("problem-kinds.json", cancellationToken);
        var existing = await db.ProblemKinds.Select(k => k.Code).ToHashSetAsync(cancellationToken);
        for (var i = 0; i < kinds.Count; i++)
        {
            kinds[i].SortOrder = i + 1;
        }

        db.ProblemKinds.AddRange(kinds.Where(k => !existing.Contains(k.Code)));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAreasAsync(CancellationToken cancellationToken)
    {
        var areas = await ReadAsync<AreaRow>("areas.json", cancellationToken);
        var existing = await db.Areas.Select(a => a.Code).ToHashSetAsync(cancellationToken);
        db.Areas.AddRange(areas.Where(a => !existing.Contains(a.Code)).Select(a => new Area
        {
            Code = a.Code,
            Name = a.Name,
            Level = a.Level,
            ParentCode = a.Parent,
            Boundary = a.Boundary is null ? null : GeoShapes.MultiPolygon(a.Boundary)
        }));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedStationsAsync(CancellationToken cancellationToken)
    {
        var stations = await ReadAsync<StationRow>("stations.json", cancellationToken);
        var existing = await db.Stations.Select(s => s.Slug).ToHashSetAsync(cancellationToken);
        db.Stations.AddRange(stations.Where(s => !existing.Contains(s.Slug)).Select(s => new Station
        {
            Slug = s.Slug,
            Line = s.Line,
            LineName = s.LineName,
            Name = s.Name,
            OtherNames = s.OtherNames,
            Location = GeoShapes.Point(s.Longitude, s.Latitude),
            AreaCode = s.AreaCode,
            Order = s.Order,
            StepFree = s.StepFree,
            OsmRef = s.OsmRef,
            Facilities = [.. s.Facilities.Select(f => new Facility { Key = f.Key, Kind = f.Kind, Label = f.Label })]
        }));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<List<T>> ReadAsync<T>(string file, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "Seed", file));
        return await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, cancellationToken) ?? [];
    }

    private sealed record AreaRow(string Code, string Name, AreaLevel Level, string? Parent, List<List<double[][]>>? Boundary);

    private sealed record StationRow(
        string Slug, string Line, string LineName, string Name, string? OtherNames, double Longitude, double Latitude,
        string AreaCode, int Order, StepFreeAccess StepFree, string? OsmRef, List<FacilityRow> Facilities);

    private sealed record FacilityRow(string Key, FacilityKind Kind, string? Label);
}
