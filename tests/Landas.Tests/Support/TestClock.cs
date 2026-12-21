namespace Landas.Tests.Support;

/// <summary>Real time plus whatever a test adds, so expiry can be tested without waiting.</summary>
public class TestClock : TimeProvider
{
    private TimeSpan _ahead;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _ahead;

    public void Advance(TimeSpan time) => _ahead += time;
}
