using Landas.Web.Models.Entities;
using Landas.Web.Services.Walkers;

namespace Landas.Tests.Services;

public class DeviceCopyTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("not json")]
    [TestCase("[1,2,3]")]
    [TestCase("\"text\"")]
    public void Nothing_usable_gives_an_empty_copy(string? json)
    {
        // Act
        var copy = DeviceCopy.Read(json);

        // Assert
        Assert.That((copy.Places.Count, copy.Needs.Count, copy.Home, copy.Work), Is.EqualTo((0, 0, (DevicePlace?)null, (DevicePlace?)null)));
    }

    [Test]
    public void A_copy_from_a_phone_is_read_and_anything_odd_is_left_out()
    {
        // Arrange
        const string json = """
            {
              "places": [
                { "id": "n1", "name": "Palengke", "area": "Pasay", "kind": "market", "lon": 121.0, "lat": 14.5 },
                { "id": "n2", "name": "No spot" },
                "a string",
                { "id": "n3", "lon": 121.0, "lat": 14.5 }
              ],
              "shortcuts": { "home": { "id": "h", "name": "Bahay", "lon": 121.01, "lat": 14.51 }, "work": 5 },
              "needs": {
                "id": "custom:a",
                "saved": [
                  { "id": "custom:a", "name": "Mama", "base": "cane_senior", "missingData": "cautious",
                    "limits": { "maxInclinePermille": 50, "minWidthCm": null, "maxKerbMm": 20, "stairsAllowed": false, "speedMps": 0.9 } },
                  { "id": "custom:b", "name": "Wrong base", "base": "jetpack", "missingData": "cautious",
                    "limits": { "maxInclinePermille": null, "minWidthCm": null, "maxKerbMm": null, "stairsAllowed": true, "speedMps": 1 } },
                  { "id": "custom:c", "name": "No limits" }
                ]
              }
            }
            """;

        // Act
        var copy = DeviceCopy.Read(json);

        // Assert
        Assert.That(copy.Places.Select(p => p.Name), Is.EqualTo(new[] { "Palengke" }));
        Assert.That(copy.Home?.Name, Is.EqualTo("Bahay"));
        Assert.That(copy.Work, Is.Null);
        var mama = copy.Needs.Single();
        Assert.That((mama.Name, mama.Base, mama.MissingData), Is.EqualTo(("Mama", WalkingBase.CaneSenior, MissingDataChoice.Cautious)));
        Assert.That(mama.Limits, Is.EqualTo(new WalkingLimits(50, null, 20, false, 0.9)));
        Assert.That(copy.ActiveNeedsId, Is.EqualTo("custom:a"));
    }

    [Test]
    public void No_more_than_fifty_of_each_are_read()
    {
        // Arrange
        var places = string.Join(",", Enumerable.Range(0, 80).Select(i => $$"""{"id":"n{{i}}","name":"P{{i}}","lon":121,"lat":14.5}"""));

        // Act
        var copy = DeviceCopy.Read($$"""{"places":[{{places}}]}""");

        // Assert
        Assert.That(copy.Places, Has.Count.EqualTo(DeviceCopy.MaxItems));
    }
}
