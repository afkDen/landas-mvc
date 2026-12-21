using Landas.Web.Services.Console;

namespace Landas.Tests.Staff;

[TestFixture]
public class EvidenceCsvTests
{
    [TestCase("=1+1", "\"'=1+1\"")]
    [TestCase("+63 912", "\"'+63 912\"")]
    [TestCase("-5", "\"'-5\"")]
    [TestCase("@SUM(A1)", "\"'@SUM(A1)\"")]
    [TestCase("  =HYPERLINK(\"x\")", "\"'  =HYPERLINK(\"\"x\"\")\"")]
    [TestCase("\t=1", "\"'\t=1\"")]
    [TestCase("\r=1", "\"'\r=1\"")]
    public void ACellThatLooksLikeAFormula_StaysText(string value, string expected) =>
        Assert.That(EvidenceCsv.Cell(value), Is.EqualTo(expected));

    [TestCase("Order 7, phase 2", "\"Order 7, phase 2\"")]
    [TestCase("the \"old\" ramp", "\"the \"\"old\"\" ramp\"")]
    [TestCase(null, "\"\"")]
    public void OtherCells_AreOnlyQuoted(string? value, string expected) => Assert.That(EvidenceCsv.Cell(value), Is.EqualTo(expected));
}
