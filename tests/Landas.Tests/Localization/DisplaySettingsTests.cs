using Landas.Web.Services.Display;

namespace Landas.Tests.Localization;

[TestFixture]
public class DisplaySettingsTests
{
    [Test]
    public void Cookie_keeps_every_choice()
    {
        // Act
        var chosen = new DisplaySettings("night", "double", HighContrast: true, Motion: false);

        // Assert
        Assert.That(DisplaySettings.FromCookie(chosen.ToCookie()), Is.EqualTo(chosen));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("dark")]
    [TestCase("pink.large.high.on")]
    [TestCase("dark.\"><script>.high.on")]
    public void Missing_or_changed_cookie_gives_the_usual_look(string? cookie)
    {
        // Act and assert
        Assert.That(DisplaySettings.FromCookie(cookie), Is.EqualTo(new DisplaySettings()));
    }
}
