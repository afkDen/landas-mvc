# How LANDAS is built

## Stack

| Part | Choice | Why |
|---|---|---|
| Framework | ASP.NET Core MVC, .NET 10 (LTS), C# | Long-term support until November 2028 |
| Data | EF Core 10 Code-First, SQL Server (LocalDB in development) | Tables come from C# classes and migrations; LocalDB is the same engine in a small install |
| Places on the map | `geography` columns through NetTopologySuite | Distance and "inside this area" queries run in the database |
| Accounts | ASP.NET Core Identity with roles, recovery codes and passkeys | Password hashing, sessions and roles come with the framework |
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

Identity: `ApplicationUser` (display name, language, trust, demo flag), `ApplicationRole`, `RoleGrant` (role within an area), `RecoveryCode` (hash only).
Places: `Area` (code, name, level, parent, boundary, demo flag), `Station`, `Facility`, `Venue`.
Reports: `ProblemKind`, `Report`, `ReportVote`, `ReportPhoto`, `PhotoFlag`, `Repair`, `RepairUpdate`.
Walkers: `SavedPlace`, `WalkingProfile`, `UserSetting`.
Community: `Mapathon`, `StreetTask`, `StreetCheck`.
Hatid: `HatidShare`, `HatidEnded`.
Other: `ActivityLog`.

- Ids are `Guid`, except where the data already has a stable code (`Area.Code`, `ProblemKind.Code`, `HatidShare.Id`).
- Photos are stored in the database (300 KB at most), so deleting a report or an account leaves no file behind.
- `Report.Location` is the exact spot, for its reporter and staff. `Report.PublicLocation` is the same spot rounded to about 20 m, and setting one sets the other. Every public filter, sort, distance and API answer uses the rounded one.
- `ReportPhoto.UploadedById` says who sent a photo. That can be someone other than the reporter, when their report joined an earlier one. Seeing a waiting photo, the data export and deleting an account all follow the sender.
- `Report.AreaCode` is worked out from the area boundaries when a spot is saved. Officer lists filter on it.
- Deleting an account removes the person's own rows. Reports, votes, repairs and street checks stay without a name.
- Spatial indexes are written by hand at the end of the `InitialCreate` migration, because EF Core cannot describe them. If you regenerate that migration, add them again.

## Map screens

`/`, `/place/{id}`, `/station/{slug}`, `/plan` and `/go` are Razor pages with `Layout_Map` and one `<div data-landas-screen="…">`. They share one TypeScript app, so moving between them does not load a page. Every other link is an ordinary page of the server. `/plan` without a destination opens the search.

- `opening.js` runs in the head. On a first visit it shows a still picture of the first map view until the live map has drawn over it.
- Three smaller parts work inside other pages and forms: `pick` (a spot), `area` (a polygon) and `view` (places from a list). Each has a version without a map. `client/README.md` has the examples and the JSON the screens expect.
- A read of the map data that fails is tried again a few times. One missing tile, icon or font never closes a map (`client/src/map/try-again.ts`). Without any street tile the page says so and offers "Try again".
- The phone keeps the reports of a square for ten minutes. A person's own report, change, removal or answer makes it ask again at once (`reports.js`, `client/src/modes/store.ts`).
- Streets, search and routing data come from the address in `client/.env`, or from this server when it has its own copy. Routes are worked out in the browser.
- The build gives the same bytes every time, with Unix line ends. CI builds it again and compares.

## Without a signal

`client/src/offline/sw.ts` is a service worker for the whole site, built to `/app/sw.js`. The server always answers first. A kept copy opens only when no answer comes, or after 6 seconds on a map page.

| Cache | Holds | Goes away |
|---|---|---|
| `landas-app-<version>` | The built files, and `/`, `/plan`, `/go`, `/offline` and `/offline/no-signal` in both languages with their styles, fonts and icons | When a new version takes over |
| `landas-areas` | Areas a person downloaded: map, street graph, search and stops from the public map data | When the person removes the area |
| `landas-seen` | The last 600 reads of public map data, so the last map view opens again | When the account signs out or changes |

- Files without a version in their address, such as the scripts of live sharing, are asked for again each time. Their copies are for when there is no signal.
- **What is never stored:** a page made for an account, an answer to a form, and anything under `/account`, `/console`, `/admin`, `/moderation`, `/h`, `/hatid` or `/api`. `rules.ts` lists what may be kept; all else goes to the server.
- **Pages without an account.** The pages are asked for without cookies. A page whose `<html data-account>` is not empty is refused, and form tokens are taken out.
- **A person's needs and saved places** for the map are in local storage, next to the id of their account. `device.js` runs in the head of every page and compares that id with `data-account`. When it differs, or when someone signs out, it removes that copy, recent searches and walks, and `landas-seen`. So two accounts on one browser never see each other's data, also without a signal. Downloaded areas are public data and stay. A walk being shared waits when the session ends, so its walker can sign in and go on; signing out or another account removes it.
- **Back online:** a kept page has no form token, so it asks `GET /api/map/context` for one.
- **Updates:** a new version waits. It takes over when a map page opens, before anything is drawn, or when a person comes back after a minute to a screen where nothing can be lost. It keeps waiting while any tab has a walk, a plan, a form or a download open. The other tabs then reload, so no page mixes two versions.
- **Saving an area** reads the archives' directories first, so the size shown is the real size. The record is written last: a stopped download leaves nothing behind.
- **Low-data mode** in Settings is kept on the phone. The map loads only when asked, and the service worker starts only with the first saved area.

**A copy of the map on the server.** `LocalMapData` looks once, at the start, for the folder in `MapData:Folder` with a `latest.json`: in the content root, then beside `Landas.sln`. When it is there, `UseLocalMapData` serves it at `/map-data/`, also in parts. Pages with a map then carry `<meta name="landas-map-data">`, which makes `dataBaseUrl()` in the client use that address, and the content policy allows no other one for the map. `CoverageService` reads the same folder. `scripts/cut-map-data.mjs` makes the copy. Its `latest.json` also lists the areas it holds and how far the whole country is in it (`areas`, `country_zoom`), so the screens can say when a place is missing. Each copy gets its own version number, because browsers keep the files of a version. An area saved from one data address is never used for the other.

`node checks/offline.mjs` in `client/` proves this in a real browser. Run it by hand after a change here.

## Shared services

| Service | Use it for |
|---|---|
| `ICurrentUser` | Who is asking. Controllers pass `Id` or `RequireId()` to services |
| `IAreaAccess` | `CanActAsync(userId, role, areaCode)` before a change, `GetScopeAsync(userId, role)` for lists |
| `IRoleGrantService` | Give or remove a staff role |
| `AdminCheck` | `IsAdminAsync(userId)`: is this person an admin now |
| `SqlErrors` | Tell a double press (`IsDuplicate`, `IsRace`) from a real fault |
| `IActivityLog` | `Add(...)` before your own `SaveChangesAsync`, so the change and its record are saved together |
| `MapCell` | Read `cell=` ids; the map asks for an 11 km square and never sends a position |
| `IAreaFinder` | The city a spot is in, from the area boundaries |
| `ReportRules` | Every limit for answers, expiry, trust and flags, without a database |
| `ReportStatusChanger` | Give a report a new state: dates, the reporter's trust and the "Updated" mark. Then save |
| `WhereLive(now)` | Reports that are on the map now |
| `GeoShapes` | Points, boxes and areas in the form SQL Server accepts |
| `RateLimits` | `[EnableRateLimiting(RateLimits.Write)]` on actions that store something |
| `IMapContextBuilder` | What a map page tells the map screens. Pages use the `_MapHead` partial, not the service |
| `IWeatherService` | Rain over one `MapCell` from Open-Meteo: kept for 15 minutes, 4 seconds to answer, "unknown" when it is down |
| `IAreaNoticeSource` | Weather notices and reported floods added to that answer. Empty until a feature registers its own |
| `ServiceResult` | What a service returns. Forms call `ModelState.AddErrors(result, text)`, the API returns `this.ToProblem(result, text)` |

How many tries are allowed is in `appsettings.json` under `RateLimits`: sign-ins in 5 minutes, new accounts in 10, typing the password again while signed in (`PasswordCheck`) in 10, other writes in 1, public lists and map data (`Read`) in 1. Sign-ins, new accounts and reads are counted by address, the others by account. A form that is refused goes to `/account/wait`; the API answers 429.
`SecurityHeaders` sets the content policy for every page: no inline scripts or styles, and map data only from the addresses listed there, or only from this server when it has its own copy. A new outside address must be added to it.

## Console and admin

`Areas/Console` and `Areas/Admin` each have an `_AreaTabs.cshtml`, which the layout shows above the page. Their services are in `Services/Console` and `Services/Admin`.

- A console page reads its area from `?place=`, because MVC keeps the name `area` for itself. `IConsoleAreas` answers only for areas of the signed-in officer. An area that is not theirs is "not found".
- `RepairRules` decides where a barrier is from the report and the repair together: needs a plan, planned, walkers are checking, still there, fixed.
- "Work is done" sets the repair to `Done` and the report back to `Pending`, so only answers from then on count. An officer can never set "fixed". When enough walkers say the problem is gone, `ReportStatusChanger` closes the report and calls `IRepairOutcome.WalkersSayFixed(repair)` in the same save. When they say "still there", the report is confirmed again and the console adds that answer to the history. A moderator cannot answer for them.
- Reports are filed under the smallest area with an outline, which today is always a city. So the roles of officer and moderator cannot be given for a barangay.
- A plan can be deleted until its work was marked as done once. After that its history stays.
- `BusyAreas` shows a map square only when five or more different people met problems there, rounds the number to 5 and leaves out today.
- Each evidence file has a number in the activity log, and an account can make ten a day. In the CSV a cell that looks like a formula gets an apostrophe, so a spreadsheet shows it as text.
- A problem kind that a report uses is switched off instead of deleted. An area that anything points at cannot be deleted.

## Saved places and walking needs

`Services/Walkers` holds `ISavedPlaceService` and `IWalkingProfileService`. Pages are `/saved` and `/needs` (list, details, create, edit, delete).

- The map page reads two calls: `ISavedPlaceService.ListForMapAsync(userId)` and `IWalkingProfileService.GetForMapAsync(userId)`. Serialized with the web defaults (camelCase) they have the shape the client reads: a saved place is `{ id, name, kind, area, lon, lat, fromDevice, approx, shortcut }`, and `own` is `{ id: "custom:<guid>", name, base, missingData, limits }`. `base` is the ready-made set in use (`standard`, `wheelchair`, `cane_senior`, `blind_low_vision`, `ligtas_night`), also when no own set is on.
- `WalkingStandards` holds the five ready-made sets and where each limit comes from. The slope and curb are stored in per mille and millimetres and typed in centimetres.
- Only one set of needs is in use. Choosing a ready-made set switches the own set off and keeps it. Deleting the set in use puts Standard back.
- A saved place has one id the map knows: the id search gave it, or `saved-<guid>`. "Open on map" is `/place/{id}?name=&kind=&at=lat,lng&area=` and "Directions" is `/plan?to={id}&name=&kind=&at=&area=`.
- "Keep the places on this phone?" is `Views/Shared/_KeepQuestion.cshtml` with `wwwroot/js/keep-places.js`. It shows once per phone, only when the phone holds places or needs, and posts them to `POST /saved/keep`. Without the script the question never shows and nothing is lost.
- The data export and account deletion in `AccountDataService` already include both tables.
- Without an account, `/needs` keeps the chosen ready-made set on the phone (`wwwroot/js/needs.js`), under the key the map reads. `?back=` holds the map screen that asked; only an address of this site is used.

## Live sharing (Hatid)

A walker shares one walk through a link. The server passes on what it cannot read.

- `wwwroot/js/hatid/sealing.js` makes a key on the walker's phone and locks the route, the name and every position with AES-GCM. The link is `/h/{id}#k={key}`. Browsers never send what follows the `#`.
- Every locked text is bound to its share and its purpose (`landas-hatid:v1:{id}:route`, `:name`, `:pos:{number}`), so it cannot be moved to another share or shown as a newer position.
- Sending needs the walker's session and the share's secret. Only the hash of the secret is stored. The number of a position must go up; a late or repeated one is ignored and gets 409.
- `HatidTiming` holds every limit without a database. Standing still for 10 minutes or being 10 minutes late asks the walker "Are you OK?". Without an answer in 5 minutes the contact's page shows a warning. "I'm OK" is quiet for 15 minutes.
- A share lasts until an hour after the arrival time, 6 hours at most. Ending deletes the route, the position and the secret at once. For 24 hours the link still says "arrived", "stopped" or "ended", and when. `HatidSweep` runs every minute.
- `picture.js` draws the walk as a plain sketch and hands it to the map part `walk` in the browser. The street map covers the sketch once it is loaded; without a map the sketch stays. Map data comes in large blocks from the public data site, and no request to our server names a place.
- `bar.js` is on every page. While a share is on, it keeps sending, shows the line at the top and asks "Are you OK?". Only one tab sends at a time. An arrival is written on the stored share first, so without a signal the same or the next page sends it again until the server answers. The walking screen fires `hatid:arrived` and listens to `hatid:changed` (`client/src/hatid/share.ts`).
- `/hatid` reads the planned walk from `sessionStorage["landas.trip.v1"]`, which the map writes when the walker leaves it. The current share is in `localStorage["landas-hatid-share-v1"]`, without any position.
- There are no push messages. The contact keeps the page open, and the texts say so.
- One account can share 3 walks at a time.

## Stations and buildings

`Services/Stations` holds `IStationService` and `IVenueService`. A venue manager sees the stations and buildings of their area; an admin sees all and can add, change and delete facilities and buildings.

- News about an elevator, ramp or gate counts for one day (`FacilityReading`). After that the page says "Not checked today". Planned repairs count on the days they last.
- Walkers can also say if something works, on the map's station page. News from the station staff wins for its one day. After that a walker may change it. An account younger than a day is thanked, but its news is not saved. Who gave the news is stored for the data export and never shown.
- `Facility.Key` is `{station}/{facility}`, the same ids as the station list the map brings along. The map's station page also lists the ones an admin added, with their news. They have no spot, so they are not drawn on the map.

## Seed data

Development creates and fills the database on start. Anywhere else, run `dotnet run --project src/Landas.Web -- --seed`. Seeding again adds only what is missing.
The demo area, its reports and the demo accounts are made in Development only. The accounts need a password, which is never in the repository: `dotnet user-secrets set "Demo:Password" "<password>" --project src/Landas.Web`.

## Mapathons

- Services are in `Services/Mapathons` and registered by `AddLandasMapathons`. `MapathonService` makes, changes, closes and deletes; `StreetCheckService` takes the two checks of a street and lets a moderator settle answers that differ; `MapathonResultsService` gives the results page and the CSV.
- `AnswerAgreement` holds the rules: two people per street, the same answers mean agreed, different answers mean a moderator decides. "I'm not sure" is never counted.
- A new mapathon is made in three steps. Each step posts its own form and carries the earlier answers in hidden fields. Only the last step saves, and the server checks everything again.
- The streets come as a list of key, name and line. The server checks each one and saves all three. `StreetTask.Line` is a `geography` line (SRID 4326); the mapathon page and the street check page hand it to the `view` map part.
- A check in progress waits in TempData, one street at a time, so going back keeps the answers.
- `/about/coverage` reads `coverage.json` from the address in `Coverage:DataRoot`, or from the server's own copy of the map data. The answer is cached for six hours, one minute when loading failed.
- The Help out page shows the newest live problems from `IReportService`. It names the kind and the place, never the day.

## Interfaces

- Pages: see the routes in `SPEC.md`. Friendly lowercase routes.
- JSON under `/api` is for the map screens: `GET /api/reports?cell=`, `GET /api/reports/{id}`, `POST /api/reports/{id}/votes`, `GET /api/weather?cell=`, `GET /api/stations/{slug}/status`, `POST /api/stations/{slug}/facilities/{facility}/report`, `GET /api/mapathons/{id}`, `GET /api/map/context`, and Hatid: `POST /api/hatid`, `PUT /api/hatid/{id}/pos`, `POST /api/hatid/{id}/heartbeat`, `POST /api/hatid/{id}/checkin`, `DELETE /api/hatid/{id}`, `DELETE /api/hatid` and, without an account, `GET /api/hatid/{id}`. Writes need the antiforgery header `RequestVerificationToken`. Errors are RFC 9457 problem details.
- Page to map screen: `<script type="application/json" id="landas-context">` holds the user, language, theme, active walking needs, saved places and antiforgery token. Map screens mount on `<div data-landas-screen="home|plan|go|pick|area|view|walk|areas" data-props='{…}'>`.

## Decisions

- **Route finding runs in the browser.** It keeps a walker's trip private and works without a signal. The server owns accounts, reports, repairs, mapathons and sharing.
- **No repository layer over EF Core.** `DbContext` already is one; services keep the rules testable.
- **Sign-in is username and password, with optional passkeys.** No email is collected.
- **A wrong password never locks an account.** After five wrong passwords for one name, that address waits ten minutes and everybody else can still sign in. A name nobody has gets the same answers.
- **The account is looked up on every request.** A new password, a removed role or a deleted account counts at once, for one small query more per request.
- **An answer about a report counts within 66 m of its public place.** That is 50 m plus the 16 m the rounding can move it, so nobody close to the real spot is refused, and trying many positions finds only the public place.
- **Evidence to print is a page, not a PDF library.** Every browser prints it or saves it as a PDF, it follows the page's language and headings, and there is no extra package to keep up to date.
- **Branches:** work goes through a branch and a pull request. See `CONTRIBUTING.md`.
- **An uploaded photo is drawn again before it is stored.** That removes the place and time a phone writes into it, and a file that only claims to be a picture fails. A photo is public only after a moderator approves it, and two people who flag it hide it again.
- **Temporary reports leave every list the moment they expire.** `ReportExpiryJob` closes them every five minutes, tells the reporter and deletes a photo nobody checked.
- **A report's note is for its reporter and for staff.** Public pages and the API also round the place and never say who sent a report or when.

## Dependencies

- `Microsoft.EntityFrameworkCore.SqlServer`, `.Design`, `.Tools`, `.SqlServer.NetTopologySuite`: data and maps in SQL Server.
- `Microsoft.AspNetCore.Identity.EntityFrameworkCore`: accounts. The pages are our own, so `Identity.UI` is not used.
- `Microsoft.AspNetCore.Diagnostics.EntityFrameworkCore`: migration help page in development.
- `SkiaSharp` (MIT licence): reads, turns, shrinks and writes photos. Linux also needs `SkiaSharp.NativeAssets.Linux.NoDependencies`, which has no system packages to install. `Directory.Build.targets` keeps its large debug files out of the build output.
- `NUnit`, `NUnit3TestAdapter`, `Microsoft.NET.Test.Sdk`, `Microsoft.AspNetCore.Mvc.Testing`: tests.
