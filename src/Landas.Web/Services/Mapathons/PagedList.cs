using Landas.Web.Models.ViewModels;

namespace Landas.Web.Services.Mapathons;

/// <summary>One page of a list, with how many pages there are.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageCount, int Total)
{
    public const int PageSize = 10;

    public static PagedList<T> Empty { get; } = new([], 1, 1, 0);

    /// <summary>Keeps the page number inside the pages that exist.</summary>
    public static int Clamp(int page, int total) => PagerPage.For(page, total, PageSize).Page;

    /// <summary>One page of a list that is already in memory.</summary>
    public static PagedList<T> Slice(IReadOnlyList<T> all, int page)
    {
        page = Clamp(page, all.Count);
        return Of([.. all.Skip((page - 1) * PageSize).Take(PageSize)], page, all.Count);
    }

    public static PagedList<T> Of(IReadOnlyList<T> items, int page, int total) =>
        new(items, page, PagerPage.For(page, total, PageSize).PageCount, total);
}
