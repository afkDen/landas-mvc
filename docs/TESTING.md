# Testing

The tests are in their own project, `tests/Landas.Tests`, and use NUnit. There are more than 700 of them. Each test has an Arrange, an Act and an Assert part, marked with comments, and each one makes its own people and rows so the order does not matter.

## Running the tests

In Visual Studio, open `Landas.sln`, then open Test Explorer from the Test menu and press Run All Tests. Group by Class or by Namespace to run one group, or right click a test or a group and choose Run. The journeys have the trait `Journey`, so grouping by Trait shows them together.

In a terminal, from the folder with `Landas.sln`:

```bash
dotnet test                                                    # everything, about 3 minutes
dotnet test --filter TestCategory=Journey                      # only the journeys, under a minute
dotnet test --filter "FullyQualifiedName~Landas.Tests.Reports" # one group, here the reports
dotnet test --filter "FullyQualifiedName~A_reported_barrier"   # one test
```

A group is a folder of `tests/Landas.Tests`, and its namespace has the same name, so `Landas.Tests.Staff` or `Landas.Tests.Pages` work the same way.

## What the tests need

The tests need SQL Server, because they use the real database with real migrations and real spatial queries. They use `(localdb)\mssqllocaldb`, which Visual Studio installs, and nothing has to be set up first. To use another server, set `ConnectionStrings__DefaultConnection` as for the app. Every test class makes its own database named `LandasTest_` and a random suffix, migrates and seeds it, and drops it when the class is done. A run that was killed halfway can leave such a database behind, and it is safe to drop it by hand.

## Test groups

| Folder | What it covers | Tests | Cases |
|---|---|---|---|
| `Data` | Seeding twice changes nothing, every point lies in the right city, stations sit near their city, demo rows say they are demos | 7 | valid, edge |
| `Localization` | English and Filipino texts exist for every key, the text lookup and its fallbacks, display settings | 20 | valid, invalid, edge |
| `Mapathons` | Mapathon rules, the seven street questions, when two answers agree, results and CSV, coverage, reading street lists, the services behind them | 128 | valid, invalid, edge |
| `Pages` | Pages and forms used over HTTP: account, saved places and needs, map, mapathons, stations, live sharing, sessions, static pages, security headers | 96 | valid, invalid |
| `Reports` | Report rules and expiry, answers from walkers, the report service, photo cleaning, moderation, the report pages and the JSON for the map | 146 | valid, invalid, edge |
| `Services` | Accounts and recovery codes, exporting and deleting an account, area access, stations, buildings, saved places, walking needs, live sharing timing, weather, rate limits, the activity log | 182 | valid, invalid, edge |
| `Staff` | The admin service, busy areas, the console, repair rules and the repair service, the console and admin pages | 86 | valid, invalid, edge |
| `Journeys` | Whole journeys, described below | 55 | valid, invalid, edge |

Valid means a normal use that should work. Invalid means wrong input, a person who may not do it, or a stale form, and the test checks that nothing was saved. Edge means a limit, a boundary or two things happening together.

## The journeys

Each journey goes through the real app in memory: real routes, forms with their antiforgery token, sign in, and SQL Server. After every step it looks at the database. All of them are in `tests/Landas.Tests/Journeys`, in one file for each part of the app, and they share one seeded database.

| Journey | What it proves |
|---|---|
| Account | A person registers, fails to sign in, signs in, changes the password, recovers with a code that works once, exports the data and deletes the account, and nothing personal is left |
| Report CRUD | Bad reports are refused, a good one is saved once, read, edited and deleted by its reporter, another person gets nothing, and a report that someone answered can no longer change |
| Report to city | A walker reports a barrier, it is confirmed by two others, an officer plans and finishes the repair, walkers confirm it is gone, the report closes, and an officer of another area sees none of it |
| Saved places | Create, read, update and delete with limits, one home at a time, a stale form refused, other people get nothing |
| Needs | The same for walking needs, with the ready-made sets and the limit of ten |
| Mapathon | An organizer makes one in three steps, two helpers check streets, a moderator settles a disagreement, progress changes, results are private to the organizer, and it is deleted |
| Stations and buildings | An admin adds, edits and deletes buildings and elevators, station staff set an elevator out of order, and a walker sees it |
| Admin | Roles are given and taken away, areas and problem kinds are created, changed and deleted, and everything is in the activity log |
| Staff pages | Every staff page for every kind of person, 42 cases, so a walker is refused each one |
| Live sharing | A walk is shared, followed through its link and ended on arrival, then no position is left; stopping all shares ends only your own |
| Photos | A wrong or small file is refused, a large photo is cleaned, a moderator approves it, two flags hide it, a moderator keeps or erases it |
| Moderation | Held reports are approved or refused by a moderator of the right city, and the reporter's trust follows |
| Database | Every migration applies to an empty database, one at a time, and seeding twice changes no table |

A journey that fails is a real finding, so none of them is skipped.

## The report and the coverage

```bash
dotnet test Landas.sln --logger "html;LogFileName=tests.html" --collect "XPlat Code Coverage"
```

The report is `tests/Landas.Tests/TestResults/tests.html`, which opens in any browser and lists every test with its result and time. The coverage file is `tests/Landas.Tests/TestResults/<a long id>/coverage.cobertura.xml`. It is XML in the Cobertura format, so Visual Studio Enterprise, Azure DevOps and report generators can read it, and its first element holds the line rate. The last full run covered 95.6 percent of the lines of the app. The `TestResults` folder is not committed.
