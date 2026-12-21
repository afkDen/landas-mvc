using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// The body of a Delete page: a question, what will happen, a Delete button that posts with an antiforgery token, and
/// a way back. Put hidden inputs (id, row version) between the tags.
/// </summary>
[HtmlTargetElement("confirm-delete", Attributes = "title,action,keep-href")]
public class ConfirmDeleteTagHelper(IHtmlHelper html) : PartTagHelper(html)
{
    protected override string View => "_ConfirmDelete";

    public string Title { get; set; } = "";
    public string? Body { get; set; }

    /// <summary>Where the form posts, for example <c>@Url.Action("Delete", new { id = Model.Id })</c>.</summary>
    public string Action { get; set; } = "";
    public string KeepHref { get; set; } = "";
    public string? DeleteLabel { get; set; }
    public string? KeepLabel { get; set; }
}
