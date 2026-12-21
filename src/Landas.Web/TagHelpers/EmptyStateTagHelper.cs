using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// Shown when a list has nothing yet: the turtle, a title and, between the tags, one sentence and one action.
/// Use <c>large</c> when the whole page is empty.
/// </summary>
[HtmlTargetElement("empty-state", Attributes = "title")]
public class EmptyStateTagHelper(IHtmlHelper html) : PartTagHelper(html)
{
    protected override string View => "_EmptyState";

    public string Title { get; set; } = "";

    /// <summary>idle, sleeping, thinking, explaining, success or empty (default).</summary>
    public string Turtle { get; set; } = "empty";

    /// <summary>A picture beside the turtle: saved, report, download, check-street or mapathon.</summary>
    public string? Object { get; set; }
    public bool Large { get; set; }
}
