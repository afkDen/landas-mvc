using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Landas.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Reports;

/// <summary>A report that changed while its edit form was open. Nothing the person typed may be lost.</summary>
public partial class ReportEditConflictTests : ReportDatabaseTest
{
    [Test]
    public async Task Edit_AfterTheReportChanged_KeepsTheTypedWords_AndTheNextSaveWorks()
    {
        // Arrange: the form was opened, then the report changed somewhere else.
        var walker = await AddWalkerAsync();
        var report = await AddReportAsync(walker.Id);
        var openedVersion = Convert.ToBase64String(report.RowVersion);
        await Db.Reports.Where(r => r.Id == report.Id).ExecuteUpdateAsync(set => set.SetProperty(r => r.Note, "from the other tab"));
        var browser = await App.CreateBrowserForAsync(walker);
        var page = $"/reports/edit/{report.Id}";
        (string, string)[] Fields(string version) =>
        [
            ("KindCode", report.KindCode), ("Note", "my long typed words"), ("RowVersion", version),
            ("Latitude", report.Location.Y.ToString(CultureInfo.InvariantCulture)),
            ("Longitude", report.Location.X.ToString(CultureInfo.InvariantCulture))
        ];

        // Act
        var refused = await browser.PostFormAsync(page, page, Fields(openedVersion));
        var html = await refused.Content.ReadAsStringAsync();
        var noteAfterRefusal = (await Reload().Reports.FindAsync(report.Id))!.Note;
        var again = await browser.PostFormAsync(page, page, Fields(WebUtility.HtmlDecode(VersionField().Match(html).Groups[1].Value)));

        // Assert
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("my long typed words").And.Contain("validation-summary-errors"));
        Assert.That(noteAfterRefusal, Is.EqualTo("from the other tab"), "the first save must not write over the other change");
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Reload().Reports.FindAsync(report.Id))!.Note, Is.EqualTo("my long typed words"));
    }

    [GeneratedRegex("name=\"RowVersion\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex VersionField();
}
