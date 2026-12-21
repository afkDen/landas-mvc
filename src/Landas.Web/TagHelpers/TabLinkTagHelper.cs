using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// Marks a navigation link as the current page. Write <c>&lt;a active-for="/console/barriers" ...&gt;</c>: the link gets
/// aria-current and the "active" class on that path and every path below it. Separate several paths with a space.
/// End a path with $ to match it exactly.
/// </summary>
[HtmlTargetElement("a", Attributes = "active-for")]
public class TabLinkTagHelper : TagHelper
{
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public string ActiveFor { get; set; } = "";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var path = ViewContext.HttpContext.Request.Path;
        if (!ActiveFor.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(rule => Matches(path, rule)))
        {
            return;
        }

        output.Attributes.SetAttribute("aria-current", "page");
        output.Attributes.SetAttribute("class", $"{output.Attributes["class"]?.Value} active".Trim());
    }

    private static bool Matches(PathString path, string rule) => rule.EndsWith('$')
        ? string.Equals(path, rule[..^1], StringComparison.OrdinalIgnoreCase)
        : path.StartsWithSegments(rule);
}
