using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.TagHelpers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Landas.Web.TagHelpers;

/// <summary>
/// One form field: label, hint, control and its validation message, tied together for screen readers. The label is
/// [Display(Name = "key")]. The control is an input; with <c>rows</c> a text area, with <c>items</c> a list, and for a
/// yes/no value a switch. Other attributes (autocomplete, maxlength, inputmode) go on the control.
/// </summary>
[HtmlTargetElement("field", Attributes = "asp-for", TagStructure = TagStructure.NormalOrSelfClosing)]
public class FieldTagHelper(IHtmlGenerator generator) : TagHelper
{
    [HtmlAttributeName("asp-for")]
    public ModelExpression For { get; set; } = null!;

    public string? Hint { get; set; }
    public string? Type { get; set; }
    public int? Rows { get; set; }
    public IEnumerable<SelectListItem>? Items { get; set; }

    /// <summary>The first, empty choice of a list.</summary>
    public string? Placeholder { get; set; }

    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var name = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        var id = TagBuilder.CreateSanitizedId(name, "_");
        var isSwitch = For.ModelExplorer.ModelType == typeof(bool) || For.ModelExplorer.ModelType == typeof(bool?);

        var label = generator.GenerateLabel(ViewContext, For.ModelExplorer, For.Name, labelText: null, htmlAttributes: new { @class = isSwitch ? "form-check-label" : "form-label" });
        var hint = MakeHint(id);
        var error = MakeError(id);
        var control = MakeControl(context, id, name, isSwitch, output.Attributes);

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.Clear();
        output.Attributes.SetAttribute("class", isSwitch ? "field form-check form-switch" : "field");
        if (isSwitch)
        {
            var words = new TagBuilder("div");
            words.InnerHtml.AppendHtml(label);
            if (hint is not null) words.InnerHtml.AppendHtml(hint);
            words.InnerHtml.AppendHtml(error);
            output.Content.AppendHtml(control).AppendHtml(words);
        }
        else
        {
            output.Content.AppendHtml(label);
            if (hint is not null) output.Content.AppendHtml(hint);
            output.Content.AppendHtml(control).AppendHtml(error);
        }
    }

    private TagHelperOutput MakeControl(TagHelperContext context, string id, string name, bool isSwitch, TagHelperAttributeList extra)
    {
        var attributes = new TagHelperAttributeList(extra);
        attributes.SetAttribute("class", isSwitch ? "form-check-input" : Items is null ? "form-control" : "form-select");
        attributes.SetAttribute("aria-describedby", Hint is null ? $"{id}-message" : $"{id}-hint {id}-message");
        if (ViewContext.ViewData.ModelState.TryGetValue(name, out var state) && state.Errors.Count > 0)
        {
            attributes.SetAttribute("aria-invalid", "true");
        }

        if (isSwitch) attributes.SetAttribute("role", "switch");
        if (Placeholder is not null && Items is null) attributes.SetAttribute("placeholder", Placeholder);

        if (Items is not null)
        {
            var select = MakeElement("select", attributes);
            if (Placeholder is not null)
            {
                var first = new TagBuilder("option");
                first.Attributes["value"] = "";
                first.InnerHtml.Append(Placeholder);
                select.Content.AppendHtml(first);
            }

            var helper = new SelectTagHelper(generator) { For = For, Items = Items, ViewContext = ViewContext };
            helper.Init(context);
            helper.Process(context, select);
            return select;
        }

        if (Rows is not null)
        {
            attributes.SetAttribute("rows", Rows);
            var area = MakeElement("textarea", attributes);
            new TextAreaTagHelper(generator) { For = For, ViewContext = ViewContext }.Process(context, area);
            return area;
        }

        var input = MakeElement("input", attributes);
        input.TagMode = TagMode.SelfClosing;
        new InputTagHelper(generator) { For = For, InputTypeName = Type, ViewContext = ViewContext }.Process(context, input);
        return input;
    }

    private static TagHelperOutput MakeElement(string tag, TagHelperAttributeList attributes) =>
        new(tag, attributes, (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

    private TagBuilder? MakeHint(string id)
    {
        if (Hint is null) return null;
        var hint = new TagBuilder("div");
        hint.AddCssClass("form-text");
        hint.Attributes["id"] = $"{id}-hint";
        hint.InnerHtml.Append(Hint);
        return hint;
    }

    private TagBuilder MakeError(string id)
    {
        var error = generator.GenerateValidationMessage(ViewContext, For.ModelExplorer, For.Name, message: null, tag: "span", htmlAttributes: null);
        error.Attributes["id"] = $"{id}-message";
        return error;
    }
}
