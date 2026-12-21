using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class PagedListTests
{
    private static List<int> Numbers(int count) => [.. Enumerable.Range(1, count)];

    [Test]
    public void A_middle_page_holds_one_page_of_items()
    {
        // Act
        var page = PagedList<int>.Slice(Numbers(25), 2);

        // Assert
        Assert.That(page.Items, Is.EqualTo(Enumerable.Range(11, PagedList<int>.PageSize)));
        Assert.That((page.Page, page.PageCount, page.Total), Is.EqualTo((2, 3, 25)));
    }

    [TestCase(0)]
    [TestCase(-4)]
    public void A_page_below_one_shows_the_first_page(int asked)
    {
        // Act and assert
        Assert.That(PagedList<int>.Slice(Numbers(25), asked).Page, Is.EqualTo(1));
    }

    [Test]
    public void A_page_past_the_end_shows_the_last_page()
    {
        // Act
        var page = PagedList<int>.Slice(Numbers(25), 99);

        // Assert
        Assert.That(page.Page, Is.EqualTo(3));
        Assert.That(page.Items, Is.EqualTo(new[] { 21, 22, 23, 24, 25 }));
    }

    [Test]
    public void No_items_still_make_one_empty_page()
    {
        // Act
        var page = PagedList<int>.Slice([], 5);

        // Assert
        Assert.That(page.Items, Is.Empty);
        Assert.That((page.Page, page.PageCount, page.Total), Is.EqualTo((1, 1, 0)));
    }
}
