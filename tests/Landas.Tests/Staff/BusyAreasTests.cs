using Landas.Web.Services.Console;

namespace Landas.Tests.Staff;

[TestFixture]
public class BusyAreasTests
{
    private static BusyAreaResult Count(int people)
    {
        var sighting = new Sighting(Guid.NewGuid(), "flooding", 14.5811, 120.9861);
        return BusyAreas.Count([sighting], Enumerable.Range(0, people).Select(_ => new Witness(sighting.ReportId, Guid.NewGuid())));
    }

    [Test]
    public void FourPeople_AreHeldBack_AndOnlyCountedAsHidden()
    {
        var result = Count(people: 4);

        Assert.That(result.Areas, Is.Empty);
        Assert.That(result.Hidden, Is.EqualTo(1));
    }

    [Test]
    public void FivePeople_AreShown() => Assert.That(Count(people: 5).Areas.Single().People, Is.EqualTo(5));

    [Test]
    public void OnePersonWithManyReports_CountsOnce()
    {
        var person = Guid.NewGuid();
        var sightings = Enumerable.Range(0, 9).Select(_ => new Sighting(Guid.NewGuid(), "flooding", 14.5811, 120.9861)).ToList();

        var result = BusyAreas.Count(sightings, sightings.Select(s => new Witness(s.ReportId, person)));

        Assert.That(result.Areas, Is.Empty);
    }

    [TestCase(1, 5)]
    [TestCase(7, 5)]
    [TestCase(8, 10)]
    [TestCase(13, 15)]
    public void People_AreRoundedToFive(int people, int shown) => Assert.That(BusyAreas.RoundPeople(people), Is.EqualTo(shown));

    [TestCase(10, 1)]
    [TestCase(15, 2)]
    [TestCase(25, 2)]
    [TestCase(30, 3)]
    public void Level_UsesTheSameCutOffsEverywhere(int people, int level) => Assert.That(BusyAreas.LevelOf(people), Is.EqualTo(level));

    [Test]
    public void ASquare_HoldsItsReports_AndNamesTheMostCommonKind()
    {
        List<Sighting> sightings =
        [
            new(Guid.NewGuid(), "flooding", 14.5811, 120.9861), new(Guid.NewGuid(), "light_out", 14.5812, 120.9862),
            new(Guid.NewGuid(), "light_out", 14.5813, 120.9863)
        ];
        var witnesses = Enumerable.Range(0, 6).Select(i => new Witness(sightings[i % 3].ReportId, Guid.NewGuid()));

        var area = BusyAreas.Count(sightings, witnesses).Areas.Single();

        Assert.That(area.KindCode, Is.EqualTo("light_out"));
        Assert.That((area.West, area.South, area.East, area.North), Is.EqualTo((120.985, 14.58, 120.9875, 14.5825)));
    }
}
