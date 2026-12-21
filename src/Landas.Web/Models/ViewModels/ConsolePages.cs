using System.ComponentModel.DataAnnotations;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Console;

namespace Landas.Web.Models.ViewModels;

/// <summary>What every console page has: the open area and the areas to choose from.</summary>
/// <param name="Area">Null when the account has no area yet.</param>
/// <param name="Title">Text key. It may use {area}.</param>
/// <param name="Intro">Text key. It may use {area}.</param>
public record ConsoleHead(ConsoleArea? Area, IReadOnlyList<AreaChoice> Areas, string Title, string Intro);

/// <summary>The console's first page: what needs the officer, and where people meet problems.</summary>
public record ConsoleOverview(
    ConsoleHead Head,
    IReadOnlyDictionary<BarrierGroup, int> Counts,
    IReadOnlyList<NamedBusyArea> BusyAreas,
    int HiddenAreas,
    DateOnly Since,
    IReadOnlyList<ProblemKind> Kinds,
    string? KindCode);

/// <summary>The list of barriers with its filters.</summary>
public record BarrierIndex(
    ConsoleHead Head,
    IReadOnlyDictionary<BarrierGroup, int> Counts,
    IReadOnlyList<BarrierItem> Items,
    BarrierGroup? Show,
    string? KindCode,
    IReadOnlyList<ProblemKind> Kinds,
    PagerPage Pager);

/// <summary>Planning a repair or changing the plan.</summary>
public class RepairForm
{
    public const int NoteMax = 200;

    /// <summary>Set by the page, not by the person.</summary>
    public Guid ReportId { get; set; }

    [Display(Name = "console_plan_date_label")]
    [DataType(DataType.Date)]
    public DateOnly? PlannedFor { get; set; }

    [Display(Name = "console_plan_note_label")]
    [StringLength(NoteMax)]
    public string? Note { get; set; }

    /// <summary>The version of the plan this form was opened with. Empty for a new plan.</summary>
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>A question page about one barrier: is the work done, or delete the plan.</summary>
public record RepairQuestion(BarrierItem Barrier, Guid RepairId, byte[] RowVersion);
