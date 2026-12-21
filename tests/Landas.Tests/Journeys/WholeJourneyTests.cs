namespace Landas.Tests.Journeys;

/// <summary>
/// Whole journeys through the real app: real routes, forms, antiforgery, sign-in and SQL Server, then a look at the
/// database. They share one seeded database, so each journey makes its own people and uses its own spots. The journeys
/// are in the other files of this class, one file for each part of the app.
/// </summary>
[TestFixture, Category("Journey")]
public partial class WholeJourneyTests : JourneyTest
{
}
