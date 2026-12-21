using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>A message inside the page: icon, one bold sentence and, between the tags, one more line or a link.</summary>
[HtmlTargetElement("notice", Attributes = "title")]
public class NoticeTagHelper(IHtmlHelper html) : PartTagHelper(html)
{
    protected override string View => "_Notice";

    public string Title { get; set; } = "";

    /// <summary>info (default), success, warning or danger, the same words Bootstrap uses.</summary>
    public string Tone { get; set; } = "info";
    public string? Icon { get; set; }

    [HtmlAttributeNotBound]
    public string IconName => Icon ?? Tone switch
    {
        "success" => "state-ok",
        "warning" => "state-unknown",
        "danger" => "state-problem",
        _ => "info",
    };
}
