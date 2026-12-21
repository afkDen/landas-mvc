namespace Landas.Web.Models.ViewModels;

/// <summary>What Views/Shared/_Pager.cshtml needs to draw page links.</summary>
public record PagerPage(int Page, int PageCount)
{
    /// <summary>Counts the pages and brings a page number from the address back into range.</summary>
    public static PagerPage For(int page, int rows, int pageSize)
    {
        var pageCount = Math.Max(1, (int)Math.Ceiling(rows / (double)pageSize));
        return new PagerPage(Math.Clamp(page, 1, pageCount), pageCount);
    }
}
