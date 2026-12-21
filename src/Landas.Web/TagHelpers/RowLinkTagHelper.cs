using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// One row of a list card: icon tile, title, one supporting line and an arrow. Put rows inside
/// <c>&lt;ul class="r2-card r2-rows"&gt;</c>. Without an href it is a plain row. Text between the tags goes on the right.
/// </summary>
[HtmlTargetElement("row-link", Attributes = "title")]
public class RowLinkTagHelper(IHtmlHelper html) : PartTagHelper(html)
{
    protected override string View => "_RowLink";

    public string Title { get; set; } = "";
    public string? Sub { get; set; }
    public string? Href { get; set; }
    public string? Icon { get; set; }

    /// <summary>Colour of the icon tile: ok (indigo), warn (amber), jade (community) or empty.</summary>
    public string? Tone { get; set; }
}
