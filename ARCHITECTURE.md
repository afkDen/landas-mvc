# How LANDAS is built

## Stack

| Part | Choice | Why |
|---|---|---|
| Framework | ASP.NET Core MVC, .NET 10 (LTS), C# | Long-term support until November 2028 |
| Data | EF Core 10 Code-First, SQL Server (LocalDB in development) | Tables come from C# classes and migrations; LocalDB is the same engine in a small install |
| Places on the map | `geography` columns through NetTopologySuite | Distance and "inside this area" queries run in the database |
| Accounts | ASP.NET Core Identity with roles, recovery codes and passkeys | Password hashing, lockout and roles come with the framework |
| Interface | Razor views, Tag Helpers, Bootstrap 5 with the LANDAS theme | Server-rendered forms that work without a script; the theme sets our colors, type and spacing |
| Map, route finder, guidance | TypeScript in `client/`, built into `wwwroot/app` | Routes are worked out on the phone, so the server never learns where someone is walking |
| Tests | NUnit in `tests/Landas.Tests` | Runs in Test Explorer and with `dotnet test` |

## Layout

```
src/Landas.Web/
  Controllers/            page controllers (thin: validate, call a service, redirect or return a view)
  Controllers/Api/        JSON for the map screens
  Areas/Console, Moderation, Admin
  Models/Entities/        domain models: what is stored
  Models/ViewModels/      data models for one form or page, with Data Annotations
  Data/                   ApplicationDbContext, Configurations/, Migrations/, Seed/
  Services/<Feature>/     interface + implementation; all rules live here
  TagHelpers/, Localization/, Resources/{en,fil}.json
  Views/, wwwroot/
client/                   TypeScript for the map screens; `npm run build` writes src/Landas.Web/wwwroot/app (committed)
tests/Landas.Tests/       NUnit
```

## Rules

1. **Controllers are thin.** No EF Core in a controller. Controllers depend on service interfaces through the constructor.
2. **Services** are `async` end to end, take a `CancellationToken`, get the time from `TimeProvider` and the user id as a parameter, and return `ServiceResult` / `ServiceResult<T>` for expected failures. Exceptions are for faults.
3. **Forms** bind to a class in `ViewModels`, never an entity. Data Annotations for shape, the service for rules. Every POST has `[ValidateAntiForgeryToken]`, redirects on success (PRG) and shows one plain message through `TempData`.
4. **Permissions** are checked in the service as well as with `[Authorize]`. An officer or organizer acts only inside their area.
5. **Entities** are configured in `Data/Configurations`, one class each. Enums are stored as text. Rows a person may edit have a `rowversion`. Delete behaviour is explicit.
6. **Words** come from `Resources/en.json` and `fil.json` through `@T["key"]`. No literal text in views or controllers. The language and the look are kept in two cookies, `landas.language` and `landas.display`, so the server can draw the first page right.
7. **Location privacy:** a walker's position is sent only when they submit a report or start a share. Hatid positions are encrypted in the browser; the key stays after the `#` in the link.
8. **Built client files are committed** so the solution opens and runs with only .NET and SQL Server installed.
9. **Pages are built from shared parts.** Bootstrap classes plus the Tag Helpers in `docs/UI.md`. No inline styles or scripts.
10. **One migration owner.** Schema changes go through one branch at a time.

## Data model

Identity: `ApplicationUser` (display name, language, trust, demo flag), `ApplicationRole`, `RoleGrant` (role within an area).
Places: `Area` (code, name, level, parent, boundary, demo flag), `Station`, `Facility`, `Venue`.
Reports: `ProblemKind`, `Report`, `ReportVote`, `ReportPhoto`, `PhotoFlag`, `Repair`, `RepairUpdate`.
Walkers: `SavedPlace`, `WalkingProfile`, `UserSetting`.
Community: `Mapathon`, `StreetTask`, `StreetCheck`.
Hatid: `HatidShare`, `HatidSubscriber`, `HatidEnded`.
Other: `WeatherNotice`, `ActivityLog`.

## Interfaces

- Pages: see the routes in `SPEC.md`. Friendly lowercase routes.
- JSON under `/api` is for the map screens: `GET /api/reports?cell=`, `GET /api/reports/{id}`, `POST /api/reports/{id}/votes`, `GET /api/weather?cell=`, `GET /api/stations/{slug}/status`, `GET /api/mapathons/{id}`, and the Hatid endpoints (`/api/hatid…`). Writes need the antiforgery header `RequestVerificationToken`. Errors are RFC 9457 problem details.
- Page to map screen: `<script type="application/json" id="landas-context">` holds the user, language, theme, active walking needs, saved places and antiforgery token. Map screens mount on `<div data-landas-screen="home|plan|go|pick|area|view" data-props='{…}'>`.

## Decisions

- **Route finding runs in the browser.** It keeps a walker's trip private and works without a signal. The server owns accounts, reports, repairs, mapathons and sharing.
- **No repository layer over EF Core.** `DbContext` already is one; services keep the rules testable.
- **Sign-in is username and password, with optional passkeys.** No email is collected.
- **Branches:** work goes through a branch and a pull request. See `CONTRIBUTING.md`.

## Dependencies

- `Microsoft.EntityFrameworkCore.SqlServer`, `.Design`, `.Tools`, `.SqlServer.NetTopologySuite`: data and maps in SQL Server.
- `Microsoft.AspNetCore.Identity.EntityFrameworkCore`: accounts.
- `Microsoft.AspNetCore.Diagnostics.EntityFrameworkCore`: migration help page in development.
- `NUnit`, `NUnit3TestAdapter`, `Microsoft.NET.Test.Sdk`, `Microsoft.AspNetCore.Mvc.Testing`: tests.
