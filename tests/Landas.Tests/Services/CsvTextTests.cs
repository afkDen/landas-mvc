using Landas.Web.Services;

namespace Landas.Tests.Services;

public class CsvTextTests
{
    [TestCase("plain", "plain")]
    [TestCase("", "")]
    [TestCase(null, "")]
    [TestCase("a,b", "\"a,b\"")]
    [TestCase("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [TestCase("two\nlines", "\"two\nlines\"")]
    [TestCase("=1+1", "'=1+1")]
    [TestCase("+63917", "'+63917")]
    [TestCase("-5", "'-5")]
    [TestCase("@SUM(A1)", "'@SUM(A1)")]
    [TestCase("\t=1", "'\t=1")]
    [TestCase("\r=1", "\"'\r=1\"")]
    [TestCase("  =1+1", "'  =1+1")]
    [TestCase("1=1", "1=1")]
    public void A_field_is_quoted_and_made_safe_for_a_spreadsheet(string? value, string expected)
    {
        // Act and assert
        Assert.That(CsvText.Field(value), Is.EqualTo(expected));
    }

    [Test]
    public void A_row_joins_its_fields_with_commas()
    {
        // Act and assert
        Assert.That(CsvText.Row(["a", null, "b,c"]), Is.EqualTo("a,,\"b,c\""));
    }
}
