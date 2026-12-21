namespace Landas.Web.Models.ViewModels;

/// <summary>What Views/Shared/_Pager.cshtml needs to draw page links.</summary>
public record PagerPage(int Page, int PageCount);

/// <summary>What Views/Shared/_Search.cshtml needs: the words searched for and the text key of the field's name.</summary>
public record SearchBox(string? Words, string LabelKey);
