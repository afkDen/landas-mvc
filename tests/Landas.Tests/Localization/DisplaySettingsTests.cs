using Landas.Web.Services.Display;

namespace Landas.Tests.Localization;

[TestFixture]
public class DisplaySettingsTests
{
    [Test]
    public void Cookie_KeepsEveryChoice()
    {
        var chosen = new DisplaySettings("night", "double", HighContrast: true, Motion: false);

        Assert.That(DisplaySettings.FromCookie(chosen.ToCookie()), Is.EqualTo(chosen));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("dark")]
    [TestCase("pink.large.high.on")]
    [TestCase("dark.\"><script>.high.on")]
    public void MissingOrChangedCookie_GivesTheUsualLook(string? cookie)
    {
        Assert.That(DisplaySettings.FromCookie(cookie), Is.EqualTo(new DisplaySettings()));
    }
}
