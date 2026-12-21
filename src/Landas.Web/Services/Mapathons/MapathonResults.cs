using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Mapathons;

/// <summary>One street in the results: its status and the answers two people agreed on, or a moderator decided.</summary>
public sealed record StreetResult(string Key, string? Name, StreetTaskStatus Status, IReadOnlyDictionary<string, string> Verified);

/// <summary>The results page of one mapathon. <c>Status</c> is the filter that was used, or null for all streets.</summary>
public sealed record MapathonResultsPage(
    Guid Id, string Name, MapathonCounts Counts, StreetTaskStatus? Status, PagedList<StreetResult> Streets);

public sealed record CsvFile(string FileName, byte[] Content);
