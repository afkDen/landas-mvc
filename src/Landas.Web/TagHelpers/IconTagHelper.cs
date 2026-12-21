using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// Draws a LANDAS icon: <c>&lt;icon name="report" /&gt;</c>. It is hidden from screen readers unless it has a label.
/// Kinds: line (default), bold (beside bold words), tint (two colours) and duo (the tab bar).
/// </summary>
[HtmlTargetElement("icon", Attributes = "name", TagStructure = TagStructure.NormalOrSelfClosing)]
public class IconTagHelper(IUrlHelperFactory urls, IFileVersionProvider versions) : TagHelper
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "line";
    public string? Label { get; set; }

    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var (prefix, box) = Kind switch
        {
            "bold" => ("ib", 24),
            "tint" => ("it", 24),
            "duo" => ("id", 16),
            _ => ("i", 24),
        };
        var sprite = urls.GetUrlHelper(ViewContext).Content("~/icons/sprite.svg");
        sprite = versions.AddFileVersionToPath(ViewContext.HttpContext.Request.PathBase, sprite);

        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"icon {output.Attributes["class"]?.Value}".Trim());
        output.Attributes.SetAttribute("width", 24);
        output.Attributes.SetAttribute("height", 24);
        output.Attributes.SetAttribute("viewBox", $"0 0 {box} {box}");
        output.Attributes.SetAttribute("focusable", "false");
        if (Label is null)
        {
            output.Attributes.SetAttribute("aria-hidden", "true");
        }
        else
        {
            output.Attributes.SetAttribute("role", "img");
            output.Attributes.SetAttribute("aria-label", Label);
        }

        var use = new TagBuilder("use");
        use.Attributes["href"] = $"{sprite}#{prefix}-{Name}";
        output.Content.SetHtmlContent(use);
    }
}
