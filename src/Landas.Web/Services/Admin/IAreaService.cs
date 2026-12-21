using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;

namespace Landas.Web.Services.Admin;

public sealed record AreaRow(string Code, string Name, AreaLevel Level, string? ParentName, bool HasBoundary, bool IsDemo);

public sealed record AreaList(IReadOnlyList<AreaRow> Items, int Total);

/// <summary>What still points at an area. An area in use cannot be deleted.</summary>
public sealed record AreaUses(int Inside, int Staff, int Reports, int Other)
{
    public bool Any => Inside + Staff + Reports + Other > 0;
}

public sealed record AreaDetails(AreaRow Area, string? ParentCode, AreaUses Uses);

/// <summary>The list of places staff can be given a role in.</summary>
public interface IAreaService
{
    Task<AreaList> ListAsync(string? search, AreaLevel? level, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Every area as "Manila (1380600000)", for the list behind an area field.</summary>
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads what someone typed in an area field: a name from the list, a number, or a name that only one area has.
    /// Null when it is none of these.
    /// </summary>
    Task<string?> FindCodeAsync(string? typed, CancellationToken cancellationToken = default);

    Task<AreaDetails?> FindAsync(string code, CancellationToken cancellationToken = default);
    Task<AreaForm?> GetFormAsync(string code, CancellationToken cancellationToken = default);
    Task<ServiceResult> CreateAsync(Guid adminId, AreaForm form, CancellationToken cancellationToken = default);
    Task<ServiceResult> EditAsync(Guid adminId, string code, AreaForm form, CancellationToken cancellationToken = default);
    Task<ServiceResult> DeleteAsync(Guid adminId, string code, byte[] rowVersion, CancellationToken cancellationToken = default);
}
