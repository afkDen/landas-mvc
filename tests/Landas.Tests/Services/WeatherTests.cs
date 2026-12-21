using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Weather;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Landas.Tests.Services;

public class WeatherTests
{
    private static readonly MapCell Manila = MapCell.Parse("145_1209")!;

    private TestClock _clock = null!;
    private FakeWeatherSite _site = null!;
    private MemoryCache _cache = null!;
    private OpenMeteoWeatherService _weather = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new TestClock();
        _site = new FakeWeatherSite(_clock);
        _cache = new MemoryCache(new MemoryCacheOptions());
        _weather = new OpenMeteoWeatherService(_site, _cache, new NoAreaNotices(), _clock, NullLogger<OpenMeteoWeatherService>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _cache.Dispose();
        _site.Dispose();
    }

    [TestCase(0.12, 3, false, false, TestName = "Under half a millimetre an hour is dry")]
    [TestCase(0.125, 3, true, false, TestName = "Half a millimetre an hour is rain")]
    [TestCase(1.875, 3, true, true, TestName = "Seven and a half millimetres an hour is heavy")]
    [TestCase(0.0, 53, false, false, TestName = "Drizzle alone is dry")]
    [TestCase(0.0, 61, true, false, TestName = "A rain code is rain")]
    [TestCase(0.0, 95, true, true, TestName = "A thunderstorm is heavy")]
    public void Reading_follows_the_rate_and_the_weather_code(double millimetresIn15Minutes, int code, bool rain, bool heavy)
    {
        // Arrange
        var answer = JsonSerializer.SerializeToElement(new { current = new { time = 1_766_300_000, interval = 900, precipitation = millimetresIn15Minutes, weather_code = code } });

        // Act
        var reading = WeatherReading.FromOpenMeteo(answer);

        // Assert
        Assert.That((reading?.Rain, reading?.Heavy), Is.EqualTo((rain, heavy)));
    }

    [TestCase("{}")]
    [TestCase("[]")]
    [TestCase("""{"current":{"time":1766300000}}""")]
    [TestCase("""{"current":{"precipitation":1.5,"weather_code":61}}""")]
    public void Reading_is_null_when_the_answer_is_not_understood(string answer)
    {
        // Act and assert
        Assert.That(WeatherReading.FromOpenMeteo(JsonSerializer.Deserialize<JsonElement>(answer)), Is.Null);
    }

    [Test]
    public async Task Service_asks_for_the_middle_of_the_cell_once_in_15_minutes()
    {
        // Arrange
        var first = await _weather.GetAsync(Manila, CancellationToken.None);
        await _weather.GetAsync(Manila, CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(16));
        await _weather.GetAsync(Manila, CancellationToken.None);

        // Act and assert
        Assert.Multiple(() =>
        {
            Assert.That((first.Source, first.Rain), Is.EqualTo(("weather", true)));
            Assert.That(_site.Asked, Has.Count.EqualTo(2));
            Assert.That(_site.Asked[0].Query, Does.Contain("latitude=14.55&longitude=120.95&"));
        });
    }

    [TestCase(HttpStatusCode.ServiceUnavailable)]
    [TestCase(null)]
    public async Task Service_says_nobody_knows_when_the_source_is_down(HttpStatusCode? failure)
    {
        // Arrange
        _site.Down = true;
        _site.Failure = failure;

        // Act
        var report = await _weather.GetAsync(Manila, CancellationToken.None);

        // Assert
        Assert.That((report.Source, report.Rain, report.ObservedAt), Is.EqualTo(("none", (bool?)null, (DateTimeOffset?)null)));
    }

    [Test]
    public async Task Service_uses_the_last_reading_for_up_to_three_hours()
    {
        // Arrange
        await _weather.GetAsync(Manila, CancellationToken.None);
        _site.Down = true;

        // Act
        _clock.Advance(TimeSpan.FromHours(2));
        var later = await _weather.GetAsync(Manila, CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(2));
        var muchLater = await _weather.GetAsync(Manila, CancellationToken.None);

        // Assert
        Assert.That((later.Source, muchLater.Source), Is.EqualTo(("weather", "none")));
    }

    [Test]
    public void An_active_notice_wins_over_a_dry_reading()
    {
        // Arrange
        var flood = new WeatherOverride("flood", "lgu", _clock.GetUtcNow().AddHours(3));
        var dry = new WeatherReading(false, false, _clock.GetUtcNow());

        // Act
        var report = WeatherReport.From(Manila.Id, dry, new AreaNotices(flood, []));

        // Assert
        Assert.That((report.Rain, report.Heavy, report.Source), Is.EqualTo(((bool?)true, true, "override")));
    }

    /// <summary>Stands in for the weather service. It always rains there.</summary>
    private sealed class FakeWeatherSite(TimeProvider clock) : HttpMessageHandler, IHttpClientFactory
    {
        public List<Uri> Asked { get; } = [];
        public bool Down { get; set; }

        /// <summary>What it answers while down. Null means it does not answer in time.</summary>
        public HttpStatusCode? Failure { get; set; } = HttpStatusCode.InternalServerError;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("https://weather.example/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            if (Down)
            {
                return Failure is { } code ? Task.FromResult(new HttpResponseMessage(code)) : throw new TaskCanceledException();
            }

            var body = new { current = new { time = clock.GetUtcNow().ToUnixTimeSeconds(), interval = 900, precipitation = 0.5, weather_code = 61 } };
            return Task.FromResult(new HttpResponseMessage { Content = JsonContent.Create(body) });
        }
    }
}
