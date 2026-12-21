using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Mapathons;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Controllers;

/// <summary>
/// Mapathons: anyone sees the open ones; organizers make, change, end and delete their own in three steps (about, area,
/// streets); the organizer reads the results. Nothing is saved before the last step. Each step carries the earlier
/// answers in hidden fields and is checked again on the server, so a changed form cannot skip a rule.
/// </summary>
[Route("mapathons")]
public class MapathonsController(
    IMapathonService mapathons,
    IMapathonResultsService results,
    ICurrentUser currentUser,
    IStringLocalizer text,
    TimeProvider time) : Controller
{
    private const string Organizers = $"{nameof(StaffRole.Organizer)},{nameof(StaffRole.Admin)}";

    [HttpGet("")]
    [EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Index(string? q, string? show, int page = 1, CancellationToken cancellationToken = default)
    {
        show = show is "ended" or "mine" ? show : "open";
        var list = await mapathons.ListAsync(new MapathonFilter(q, show, page), currentUser.Id, cancellationToken);
        return View(new MapathonListPage(
            list, show, q, CanOrganize: IsOrganizer(), CanSettle: IsModerator(), SignedIn: currentUser.IsSignedIn));
    }

    [HttpGet("{id:guid}")]
    [EnableRateLimiting(RateLimits.Read)]
    public async Task<IActionResult> Details(Guid id, int page = 1, CancellationToken cancellationToken = default)
    {
        var mapathon = await mapathons.GetAsync(id, currentUser.Id, cancellationToken);
        return mapathon is null
            ? NotFound()
            : View(new MapathonPage(mapathon, PagedList<StreetRow>.Slice(mapathon.Streets, page), currentUser.IsSignedIn));
    }

    // ---------- making one: about, area, streets ----------

    [Authorize(Roles = Organizers)]
    [HttpGet("create")]
    public IActionResult Create() => View(new MapathonAboutForm { LastDay = PhilippineTime.Today(time).AddDays(14) });

    /// <summary>Checks step 1 and shows step 2. With <c>back</c> it only shows step 1 again.</summary>
    [Authorize(Roles = Organizers)]
    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(MapathonAboutForm form, bool back, CancellationToken cancellationToken)
    {
        if (back)
        {
            ModelState.Clear();
            return View(form);
        }

        return ModelState.IsValid
            ? View("CreateArea", await WithAreasAsync(CopyAbout(new MapathonAreaForm(), form), cancellationToken))
            : View(form);
    }

    /// <summary>Checks step 2 and shows step 3. With <c>back</c> it only shows step 2 again.</summary>
    [Authorize(Roles = Organizers)]
    [HttpPost("create/area")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateArea(MapathonAreaForm form, bool back, CancellationToken cancellationToken)
    {
        if (!back && !StepOneIsValid())
        {
            ModelState.Clear();
            return View("Create", form);
        }

        if (back)
        {
            ModelState.Clear();
            return View("CreateArea", await WithAreasAsync(form, cancellationToken));
        }

        if (ModelState.IsValid)
        {
            var place = await mapathons.CheckPlaceAsync(currentUser.RequireId(), form.ToPlace(), cancellationToken);
            if (place.Succeeded)
            {
                return View("CreateStreets", CopyArea(new MapathonStreetsForm(), form));
            }

            ModelState.AddErrors(place, text);
        }

        return View("CreateArea", await WithAreasAsync(form, cancellationToken));
    }

    /// <summary>Makes the mapathon, or shows step 3 again with what to fix.</summary>
    [Authorize(Roles = Organizers)]
    [HttpPost("create/streets")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> CreateStreets(MapathonStreetsForm form, CancellationToken cancellationToken)
    {
        if (!StepOneIsValid())
        {
            ModelState.Clear();
            return View("Create", form);
        }

        if (ModelState.IsValid)
        {
            var created = await mapathons.CreateAsync(
                currentUser.RequireId(),
                new NewMapathon(form.Name, form.Description, form.LastDay!.Value, form.ToPlace(), form.StreetsJson),
                cancellationToken);
            if (created.Succeeded)
            {
                TempData["Success"] = created.MessageKey;
                return RedirectToAction(nameof(Details), new { id = created.Value });
            }

            ModelState.AddErrors(created, text);
        }

        return View("CreateStreets", form);
    }

    // ---------- changing, ending and deleting ----------

    [Authorize]
    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var found = await ManagedAsync(id, cancellationToken);
        if (!found.Succeeded)
        {
            return this.ToErrorPage(found);
        }

        var mapathon = found.Value;
        if (mapathon.IsEnded)
        {
            TempData["Error"] = "mapathon_error_ended";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new MapathonEditForm
        {
            Id = id,
            Name = mapathon.Name,
            Description = mapathon.Description,
            LastDay = mapathon.EndsAt is { } ends ? PhilippineTime.DayOf(ends) : null,
            RowVersion = mapathon.RowVersion
        });
    }

    [Authorize]
    [HttpPost("{id:guid}/edit")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Edit(Guid id, MapathonEditForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await mapathons.UpdateAsync(currentUser.RequireId(), id, form.ToChanges(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = result.MessageKey;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (result.Error is ServiceError.NotFound or ServiceError.Forbidden)
        {
            return this.ToErrorPage(result);
        }

        if (result.Error == ServiceError.Conflict)
        {
            // Someone else changed it first. The page shows what is stored now, with a new row version.
            TempData["Error"] = result.MessageKey;
            return RedirectToAction(nameof(Edit), new { id });
        }

        ModelState.AddErrors(result, text);
        return View(form);
    }

    [Authorize]
    [HttpGet("{id:guid}/close")]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
    {
        var found = await ManagedAsync(id, cancellationToken);
        return found.Succeeded ? View(new MapathonRowForm { Id = id, RowVersion = found.Value.RowVersion }) : this.ToErrorPage(found);
    }

    [Authorize]
    [HttpPost("{id:guid}/close")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Close(Guid id, MapathonRowForm form, CancellationToken cancellationToken)
    {
        var result = await mapathons.CloseAsync(currentUser.RequireId(), id, form.RowVersion, cancellationToken);
        return Finish(result, RedirectToAction(nameof(Details), new { id }));
    }

    [Authorize]
    [HttpGet("{id:guid}/delete")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var found = await ManagedAsync(id, cancellationToken);
        return found.Succeeded ? View(found.Value) : this.ToErrorPage(found);
    }

    [Authorize]
    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> Delete(Guid id, MapathonRowForm form, CancellationToken cancellationToken)
    {
        var result = await mapathons.DeleteAsync(currentUser.RequireId(), id, form.RowVersion, cancellationToken);
        return Finish(result, RedirectToAction(nameof(Index)));
    }

    // ---------- results ----------

    [Authorize]
    [HttpGet("{id:guid}/results")]
    public async Task<IActionResult> Results(Guid id, string? status, int page = 1, CancellationToken cancellationToken = default)
    {
        var shown = Enum.TryParse<StreetTaskStatus>(status, ignoreCase: true, out var parsed) ? parsed : (StreetTaskStatus?)null;
        var result = await results.GetAsync(currentUser.RequireId(), id, shown, page, cancellationToken);
        return result.Succeeded ? View(result.Value) : this.ToErrorPage(result);
    }

    [Authorize]
    [HttpGet("{id:guid}/results.csv")]
    public async Task<IActionResult> ResultsCsv(Guid id, CancellationToken cancellationToken)
    {
        var result = await results.ExportCsvAsync(currentUser.RequireId(), id, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToErrorPage(result);
        }

        return File(result.Value.Content, "text/csv; charset=utf-8", result.Value.FileName);
    }

    // ---------- helpers ----------

    private bool IsOrganizer() => currentUser.IsInRole(StaffRole.Organizer) || currentUser.IsInRole(StaffRole.Admin);

    private bool IsModerator() => currentUser.IsInRole(StaffRole.Moderator) || currentUser.IsInRole(StaffRole.Admin);

    /// <summary>The mapathon when this person may change it, else why not.</summary>
    private async Task<ServiceResult<MapathonDetails>> ManagedAsync(Guid id, CancellationToken cancellationToken)
    {
        var mapathon = await mapathons.GetAsync(id, currentUser.Id, cancellationToken);
        if (mapathon is null)
        {
            return ServiceResult<MapathonDetails>.Fail(ServiceError.NotFound, "community_mapathon_missing");
        }

        return mapathon.CanManage
            ? ServiceResult<MapathonDetails>.Ok(mapathon)
            : ServiceResult<MapathonDetails>.Fail(ServiceError.Forbidden, "mapathon_error_not_yours");
    }

    /// <summary>One message after the redirect: what happened, or why it did not work.</summary>
    private IActionResult Finish(ServiceResult result, IActionResult next)
    {
        if (result.Error is ServiceError.NotFound or ServiceError.Forbidden)
        {
            return this.ToErrorPage(result);
        }

        TempData[result.Succeeded ? "Success" : "Error"] = result.MessageKey;
        return next;
    }


    /// <summary>Step 1 fields must still be right when a later step arrives.</summary>
    private bool StepOneIsValid() => !ModelState.Keys.Any(key =>
        key is nameof(MapathonAboutForm.Name) or nameof(MapathonAboutForm.Description) or nameof(MapathonAboutForm.LastDay)
        && ModelState[key]!.Errors.Count > 0);

    private async Task<MapathonAreaForm> WithAreasAsync(MapathonAreaForm form, CancellationToken cancellationToken)
    {
        var choices = await mapathons.AreaChoicesAsync(currentUser.RequireId(), cancellationToken);
        form.Areas = [.. choices.Select(a => new SelectListItem(a.Name, a.Code))];
        return form;
    }

    private static T CopyAbout<T>(T to, MapathonAboutForm from) where T : MapathonAboutForm
    {
        to.Name = from.Name;
        to.Description = from.Description;
        to.LastDay = from.LastDay;
        return to;
    }

    private static T CopyArea<T>(T to, MapathonAreaForm from) where T : MapathonAreaForm
    {
        CopyAbout(to, from);
        to.AreaCode = from.AreaCode;
        to.Shape = from.Shape;
        to.West = from.West;
        to.South = from.South;
        to.East = from.East;
        to.North = from.North;
        return to;
    }
}
