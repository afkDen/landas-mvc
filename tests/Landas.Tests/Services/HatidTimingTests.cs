using Landas.Web.Models.Entities;
using Landas.Web.Services.Hatid;

namespace Landas.Tests.Services;

[TestFixture]
public class HatidTimingTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>A walk that should arrive after one hour, with ten minutes of grace.</summary>
    private static HatidShare Walk() => new()
    {
        CreatedAt = Start, DeadlineAt = Start.AddHours(1), GraceSeconds = 600, ExpiresAt = Start.AddHours(2.2)
    };

    [TestCase(69, null, null, Description = "still inside the grace")]
    [TestCase(70, HatidAlert.Overdue, null, Description = "the walker is asked first")]
    [TestCase(74, HatidAlert.Overdue, null, Description = "and has five minutes to answer")]
    [TestCase(75, HatidAlert.Overdue, HatidAlert.Overdue, Description = "then contacts see it")]
    public void CheckIn_when_late_asks_the_walker_before_contacts_see_it(int minutes, HatidAlert? ask, HatidAlert? alert)
    {
        // Act
        var result = HatidTiming.CheckIn(Walk(), Start.AddMinutes(minutes));

        // Assert
        Assert.That((result.Ask, result.Alert), Is.EqualTo((ask, alert)));
    }

    [Test]
    public void CheckIn_when_standing_still_asks_after_ten_minutes()
    {
        // Arrange
        var walk = Walk();
        walk.StillSince = Start;

        // Act and assert
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(9)).Ask, Is.Null);
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(10)).Ask, Is.EqualTo(HatidAlert.Stop));
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(15)).Alert, Is.EqualTo(HatidAlert.Stop));
    }

    [Test]
    public void CheckIn_after_an_answer_starts_again_and_forgets_the_old_alert()
    {
        // Arrange: contacts were told at 75 minutes, then the walker answered at 80.
        var walk = Walk();
        walk.OverdueToldAt = Start.AddMinutes(75);
        walk.SnoozeUntil = Start.AddMinutes(95);

        // Assert
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(94)), Is.EqualTo(new HatidCheckIn(null, null, null)));
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(96)).Ask, Is.EqualTo(HatidAlert.Overdue));
        Assert.That(HatidTiming.CheckIn(walk, Start.AddMinutes(96)).Alert, Is.Null);
    }

    [TestCase(1, 2, 10)]
    [TestCase(5.5, 6, 0, Description = "never longer than six hours")]
    public void ExpiryFor_is_an_hour_after_the_grace_and_at_most_six_hours(double arriveAfterHours, int hours, int minutes)
    {
        // Act
        var expires = HatidTiming.ExpiryFor(Start, Start.AddHours(arriveAfterHours), 600);

        // Assert
        Assert.That(expires - Start, Is.EqualTo(new TimeSpan(hours, minutes, 0)));
    }
}
