using Landas.Web.Services.Mapathons;

namespace Landas.Web.Models.ViewModels;

/// <summary>The list of mapathons. <c>Show</c> is "open", "ended" or "mine".</summary>
public record MapathonListPage(
    PagedList<MapathonSummary> Mapathons, string Show, string? Search, bool CanOrganize, bool CanSettle, bool SignedIn);

/// <summary>One mapathon with one page of its streets.</summary>
public record MapathonPage(MapathonDetails Mapathon, PagedList<StreetRow> Streets, bool SignedIn);

/// <summary>One question of a street check, on its own screen.</summary>
public record CheckQuestionPage(StreetToCheck Street, int Step, string Question, string? Chosen);

/// <summary>The summary before sending: every question with the answer given. The key makes a double tap send once.</summary>
public record CheckReviewPage(StreetToCheck Street, IReadOnlyDictionary<string, string> Answers, Guid SubmissionKey);

/// <summary>The thank-you page after a check was sent.</summary>
public record CheckDonePage(StreetToCheck Street, IReadOnlyDictionary<string, string> Answers);

/// <summary>The coverage list. <c>Areas</c> is null when the published list could not be loaded.</summary>
public record CoveragePage(PagedList<CoverageArea>? Areas, string? Search, string ExtractDate);
