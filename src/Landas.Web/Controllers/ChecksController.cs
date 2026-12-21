using System.Text.Json;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>
/// The street check: seven questions, one per screen, then a summary to send. The answers so far wait in TempData
/// (one street at a time), so going back keeps them and nothing is stored until the person sends.
/// </summary>
[Authorize]
[Route("checks")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ChecksController(IStreetCheckService checks, ICurrentUser currentUser, IStringLocalizer text) : Controller
{
    private const string DraftKey = "CheckDraft";

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Start(Guid id, CancellationToken cancellationToken)
    {
        var street = await checks.GetStreetAsync(id, currentUser.Id, cancellationToken);
        return street is null ? NotFound() : View(street);
    }

    [HttpGet("{id:guid}/{step:int:range(1,7)}")]
    public async Task<IActionResult> Question(Guid id, int step, CancellationToken cancellationToken)
    {
        var street = await FindOpenStreetAsync(id, cancellationToken);
        if (street is null)
        {
            return RedirectToAction(nameof(Start), new { id });
        }

        var question = CheckQuestions.Ids[step - 1];
        return View(new CheckQuestionPage(street, step, question, ReadDraft(id).Answers.GetValueOrDefault(question)));
    }

    [HttpPost("{id:guid}/{step:int:range(1,7)}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Question(Guid id, int step, CheckAnswerForm form, CancellationToken cancellationToken)
    {
        var street = await FindOpenStreetAsync(id, cancellationToken);
        if (street is null)
        {
            return RedirectToAction(nameof(Start), new { id });
        }

        var question = CheckQuestions.Ids[step - 1];
        if (!CheckQuestions.IsAnswer(question, form.Answer))
        {
            ModelState.Clear();
            ModelState.AddModelError(nameof(form.Answer), text["community_audit_pick_one"]);
            return View(new CheckQuestionPage(street, step, question, null));
        }

        var draft = ReadDraft(id);
        draft.Answers[question] = form.Answer!;
        SaveDraft(id, draft);
        return step < CheckQuestions.Ids.Count
            ? RedirectToAction(nameof(Question), new { id, step = step + 1 })
            : RedirectToAction(nameof(Review), new { id });
    }

    /// <summary>The summary. Anything not answered yet sends the person back to that question.</summary>
    [HttpGet("{id:guid}/review")]
    public async Task<IActionResult> Review(Guid id, CancellationToken cancellationToken)
    {
        var street = await FindOpenStreetAsync(id, cancellationToken);
        if (street is null)
        {
            return RedirectToAction(nameof(Start), new { id });
        }

        var draft = ReadDraft(id);
        var firstOpen = CheckQuestions.Ids.ToList().FindIndex(question => !draft.Answers.ContainsKey(question));
        return firstOpen >= 0
            ? RedirectToAction(nameof(Question), new { id, step = firstOpen + 1 })
            : View(new CheckReviewPage(street, draft.Answers, draft.SubmissionKey));
    }

    [HttpPost("{id:guid}/send")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Send(Guid id, CancellationToken cancellationToken)
    {
        var draft = ReadDraft(id);
        var result = await checks.SubmitAsync(currentUser.RequireId(), id, draft.SubmissionKey, draft.Answers, cancellationToken);
        if (result.Succeeded)
        {
            TempData.Remove(DraftKey);
            return RedirectToAction(nameof(Done), new { id });
        }

        if (result.Error == ServiceError.NotFound)
        {
            return NotFound();
        }

        TempData["Error"] = result.MessageKey;
        if (result.Error == ServiceError.Invalid)
        {
            return RedirectToAction(nameof(Review), new { id });
        }

        // The street cannot take these answers any more: say why, and go back to its mapathon.
        TempData.Remove(DraftKey);
        var street = await checks.GetStreetAsync(id, currentUser.Id, cancellationToken);
        return street is null ? NotFound() : RedirectToAction("Details", "Mapathons", new { id = street.MapathonId });
    }

    [HttpGet("{id:guid}/done")]
    public async Task<IActionResult> Done(Guid id, CancellationToken cancellationToken)
    {
        var street = await checks.GetStreetAsync(id, currentUser.Id, cancellationToken);
        var mine = await checks.GetMyAnswersAsync(id, currentUser.RequireId(), cancellationToken);
        return street is null ? NotFound() : mine is null ? RedirectToAction(nameof(Start), new { id }) : View(new CheckDonePage(street, mine));
    }

    /// <summary>The street, when this person can still answer for it. Otherwise the start page says why not.</summary>
    private async Task<StreetToCheck?> FindOpenStreetAsync(Guid id, CancellationToken cancellationToken)
    {
        var street = await checks.GetStreetAsync(id, currentUser.Id, cancellationToken);
        return street is { IsOpen: true, IsFull: false, CheckedByMe: false } ? street : null;
    }

    private Draft ReadDraft(Guid taskId)
    {
        try
        {
            if (TempData.Peek(DraftKey) is string json && JsonSerializer.Deserialize<Draft>(json) is { } draft && draft.TaskId == taskId)
            {
                draft.Answers = CheckQuestions.Clean(draft.Answers);
                return draft;
            }
        }
        catch (JsonException)
        {
            // A draft that cannot be read is the same as none.
        }

        return new Draft { TaskId = taskId, SubmissionKey = Guid.NewGuid() };
    }

    private void SaveDraft(Guid taskId, Draft draft)
    {
        draft.TaskId = taskId;
        TempData[DraftKey] = JsonSerializer.Serialize(draft);
    }

    /// <summary>What a person has answered so far on one street. The key makes sending twice store once.</summary>
    private sealed class Draft
    {
        public Guid TaskId { get; set; }
        public Guid SubmissionKey { get; set; }
        public Dictionary<string, string> Answers { get; set; } = [];
    }
}
