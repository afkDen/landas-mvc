using System.Globalization;
using Landas.Web.Localization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Landas.Tests.Localization;

[TestFixture]
public class JsonStringLocalizerTests
{
    private WebApplicationFactory<Program> _factory = null!;
    private IStringLocalizer _text = null!;
    private CultureInfo _before = null!;

    [OneTimeSetUp]
    public void Start()
    {
        _factory = new WebApplicationFactory<Program>();
        _text = _factory.Services.GetRequiredService<IStringLocalizer>();
        _before = CultureInfo.CurrentUICulture;
    }

    [TearDown]
    public void RestoreLanguage() => CultureInfo.CurrentUICulture = _before;

    [OneTimeTearDown]
    public void Stop() => _factory.Dispose();

    [TestCase("en-PH", "Settings")]
    [TestCase("fil-PH", "Mga setting")]
    [TestCase("ja-JP", "Settings")]
    public void Text_follows_the_language_and_falls_back_to_english(string culture, string expected)
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo(culture);

        // Act and assert
        Assert.That(_text["route_settings"].Value, Is.EqualTo(expected));
    }

    [Test]
    public void NamedInputs_are_filled_in()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en-PH");

        // Act
        var result = _text["ui_page_of", new { page = 2, count = 5 }];

        // Assert
        Assert.That(result.Value, Is.EqualTo("Page 2 of 5"));
    }

    [TestCase(0, "No one has opened your link yet.")]
    [TestCase(1, "One person has opened your link.")]
    [TestCase(4, "4 people have opened your link.")]
    public void Counts_choose_the_right_sentence(int count, string expected)
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en-PH");

        // Act and assert
        Assert.That(_text["hatid_active_viewers", new { count }].Value, Is.EqualTo(expected));
    }

    [Test]
    public void Unknown_key_returns_the_key_without_an_error()
    {
        // Act
        var result = _text["no_such_key"];

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("no_such_key"));
            Assert.That(result.ResourceNotFound, Is.True);
        });
    }

    [Test]
    public void Date_is_shown_in_philippine_time()
    {
        // Act
        CultureInfo.CurrentCulture = new CultureInfo("en-PH");
        var lateInTheDayUtc = new DateTimeOffset(2026, 12, 20, 17, 0, 0, TimeSpan.Zero);

        // Assert
        Assert.That(lateInTheDayUtc.ToPhilippineDate(), Is.EqualTo("December 21, 2026"));
    }
}
