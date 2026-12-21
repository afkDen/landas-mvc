using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// Base for the LANDAS parts. Each part is a class with the attributes a page may set, and a small view in
/// Views/Shared/Parts that holds its HTML. The part passes itself to that view.
/// </summary>
public abstract class PartTagHelper(IHtmlHelper html) : TagHelper
{
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    /// <summary>What the page wrote between the tags.</summary>
    [HtmlAttributeNotBound]
    public IHtmlContent? Content { get; private set; }

    [HtmlAttributeNotBound]
    protected abstract string View { get; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var content = await output.GetChildContentAsync();
        Content = content.IsEmptyOrWhiteSpace ? null : content;

        ((IViewContextAware)html).Contextualize(ViewContext);
        output.TagName = null;
        output.Content.SetHtmlContent(await html.PartialAsync($"~/Views/Shared/Parts/{View}.cshtml", this));
    }
}
