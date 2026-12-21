using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Reports;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Controllers.Api;

/// <summary>Reports for the map screens. Nothing here says who sent a report or when.</summary>
[ApiController, Route("api/reports")]
public class ReportsApiController(IReportService reports, IReportVoteService votes, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>The live reports and floods of one map square.</summary>
    [HttpGet, EnableRateLimiting(RateLimits.Read)]
    public async Task<ActionResult<MapReportsAnswer>> GetForMap(string? cell, CancellationToken cancellationToken)
    {
        if (MapCell.Parse(cell) is not { } square)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest);
        }

        return new MapReportsAnswer(
            square.Id,
            await reports.GetFloodsAsync(square, cancellationToken),
            await reports.GetForMapAsync(square, cancellationToken));
    }

    [HttpGet("{id:guid}"), EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> GetOne(Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.GetDetailsAsync(id, currentUser.Id, cancellationToken);
        if (report is { MovedToId: { } movedTo })
        {
            return Ok(new { moved_to = movedTo });
        }

        // A report that is still being checked is not for the map, not even for its reporter.
        if (report is not { State: { } state })
        {
            return Problem(statusCode: StatusCodes.Status404NotFound);
        }

        var photo = report.Photo is { Status: PhotoStatus.Approved } shown && report.IsLive
            ? new MapPhoto(shown.Id, Url.Action("Show", "ReportPhotos", new { id = shown.Id })!, shown.Width, shown.Height)
            : null;
        return Ok(new MapReportDetails(
            report.Id, report.Kind.Code, report.Tier == ProblemTier.Permanent, state,
            ReportRules.ToPublicPlace(report.Longitude), ReportRules.ToPublicPlace(report.Latitude), photo, report.IsYours));
    }

    /// <summary>
    /// "Still there" or "gone" from someone near it. The answer never says why a vote was not counted, because that
    /// would help people who try to cheat.
    /// </summary>
    [HttpPost("{id:guid}/votes"), Authorize, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Vote(Guid id, MapVote vote, CancellationToken cancellationToken)
    {
        var answer = vote.Answer == "yes" ? VoteKind.StillThere : VoteKind.Cleared;
        var result = await votes.CastAsync(currentUser.RequireId(), id, answer, vote.Lat!.Value, vote.Lon!.Value, cancellationToken);
        return result.Succeeded
            ? Ok(new { received = true, counted = result.Value == VoteEligibility.Counted })
            : Problem(statusCode: StatusCodes.Status404NotFound);
    }
}

public sealed record MapReportsAnswer(string Cell, IReadOnlyList<MapFlood> Floods, IReadOnlyList<MapReport> Reports);

public sealed record MapReportDetails(
    Guid Id, string Hazard, bool Lasting, PublicReportState State, double Lon, double Lat, MapPhoto? Photo, bool Yours);

public sealed record MapPhoto(Guid Id, string Url, int Width, int Height);

/// <summary>An answer sent from the map.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class MapVote
{
    [Required, RegularExpression("yes|no")]
    public string? Answer { get; set; }

    [Required, Range(4.5, 21.2)]
    public double? Lat { get; set; }

    [Required, Range(116.9, 126.7)]
    public double? Lon { get; set; }
}
