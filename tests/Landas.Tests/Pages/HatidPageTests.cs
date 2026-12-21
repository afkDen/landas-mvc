using System.Net;
using System.Text.RegularExpressions;
using Landas.Tests.Support;

namespace Landas.Tests.Pages;

public partial class HatidPageTests : DatabaseTest
{
    [Test]
    public async Task StartPage_SignedOut_AsksToSignInAndComesBack()
    {
        using var browser = App.CreateBrowser();

        var html = await browser.GetStringAsync("/hatid");

        Assert.That(html, Does.Contain("Sign in to share your walk").And.Contain("/account/login?returnUrl=/hatid"));
    }

    [Test]
    public async Task ViewerPage_IsNeverKeptIndexedOrPassedOn()
    {
        using var browser = App.CreateBrowser();

        using var response = await browser.GetAsync($"/h/{SealedBox.RandomText(16)}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
        Assert.That(response.Headers.GetValues("Referrer-Policy"), Is.EqualTo(new[] { "no-referrer" }));
        Assert.That(response.Headers.GetValues("X-Robots-Tag"), Is.EqualTo(new[] { "noindex, nofollow" }));
    }

    [Test]
    public async Task StopAll_FromAnyPhone_SaysHowManySharesStopped()
    {
        var walker = await AddUserAsync();
        using var browser = await App.SignInAsync(walker.UserName!, Password);

        using var response = await browser.PostFormAsync("/hatid", "/hatid/stop-all");
        var html = await browser.GetStringAsync(response.Headers.Location!);

        Assert.That(html, Does.Contain("Nothing was shared."));
    }

    /// <summary>The scripts read their words from the page, so a word missing there would break the walk.</summary>
    [TestCase("/hatid", "start.js")]
    [TestCase("/h/abc", "viewer.js")]
    [TestCase("/hatid/bar", "bar.js")]
    public async Task EveryTextAScriptUses_IsOnItsPage(string page, string script)
    {
        using var browser = App.CreateBrowser();

        var code = await browser.GetStringAsync($"/js/hatid/{script}");
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync(page));

        var keys = TextKey().Matches(code).Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.That(keys, Is.Not.Empty);
        Assert.That(keys.Where(key => !Regex.IsMatch(html, $"\"{key}\":\"(?!{key}\")")), Is.Empty);
    }

    [GeneratedRegex(@"'((?:share_)?hatid_[a-z_]+)'")]
    private static partial Regex TextKey();
}
