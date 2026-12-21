# What LANDAS does

LANDAS helps people in the Philippines walk to where they are going when the usual directions do not work for them. A route that is fine for one person can be impossible for someone in a wheelchair, and maps rarely mention the missing curb ramp or the stairs at the footbridge.

It is an ASP.NET Core MVC web app that works on a phone and on a desktop, in English and Filipino.

## Users and jobs

- Walker (wheelchair user, blind walker, senior, parent with a stroller, night-shift worker): find a walk that fits their needs, and be told honestly what is not checked yet.
- Helper: report a problem on a street, say whether it is still there, check a street in a mapathon.
- City officer (LGU or PDAO): see confirmed barriers, plan repairs, download evidence.
- Moderator, organizer, venue manager, admin: keep reports clean, run mapathons, update station status, manage roles and areas.

## Goals

- Walking routes that respect a person's needs, on a map that shows sidewalks, crossings and barriers.
- Reports that people create, confirm and close, stored in SQL Server.
- A console a city officer can act from.
- Calm, plain screens in English and Filipino that work on a phone and a desktop.

## Non-goals

- An Android package, paid services, contact with real government offices.

## Pages

| Area | Routes |
|---|---|
| Map, search, place and station | `/`, `/place/{id}`, `/station/{slug}` |
| Plan and walk | `/plan`, `/go` |
| Reports | `/reports`, `/reports/create`, `/reports/details/{id}`, `/reports/edit/{id}`, `/reports/delete/{id}`, `/reports/mine`, `/reports/photos/{id}` |
| Saved places | `/saved` with create, edit, delete |
| Maps without a signal | `/offline`; `/offline/no-signal` takes the place of a page that needs the server |
| Walking needs | `/needs` with create, edit, delete and use. A visitor can use a ready-made set on the phone. `?back=` returns to the map |
| Account | `/account/register`, `/account/login`, `/account/manage`, recovery codes, passkeys, export, delete |
| Live sharing (Hatid) | `/hatid`, `/h/{id}` |
| Stations and buildings (staff) | `/venues`, `/venues/stations/{slug}`, `/venues/facilities/status/{id}`; for admins also adding, changing and deleting a facility. `/venues/buildings` with details, create, edit, delete |
| Help out | `/help`, `/mapathons` with create (three steps), edit, close, delete, `/mapathons/{id}/results` and `results.csv`, `/mapathons/settle`, `/checks/{id}` with `/checks/{id}/{1-7}`, `review` and `done` |
| Console | `/console`, `/console/barriers`, `/console/barriers/{id}`, `/console/repairs` (create, edit, done, delete), `/console/evidence` |
| Moderation and admin | `/moderation`, `/moderation/photos`, `/moderation/duplicates`, `/admin/roles`, `/admin/areas`, `/admin/kinds`, `/admin/log` |
| About | `/privacy`, `/safety`, `/about/data`, `/about/coverage`, `/settings`, `/you` |

## Features and how to tell they work

A box is ticked once the feature is on `main` and someone has tried it in a browser.

- [x] AC1: The solution builds without warnings in Visual Studio or with `dotnet build`, and one command creates and fills the database.
- [x] AC2: A visitor can register, sign in, sign out, change a password, recover the account with a code, export their data and delete the account.
- [x] AC3: A signed-in walker can create, read, update and delete a report, picking the spot on a map; the row is in SQL Server.
- [x] AC4: Other walkers can say a report is still there or gone, and enough answers confirm or close it.
- [x] AC5: A walker can create, read, update and delete saved places and walking-needs profiles, and planning uses them.
- [x] AC6: The map shows real streets, reports and stations, and search finds places in Metro Manila and Cebu.
- [x] AC7: Planning returns route choices that differ for a real reason, and confirmed barriers change them.
- [x] AC8: Walking guidance gives turn-by-turn directions with voice, vibration and a map.
- [x] AC9: Hatid shares a live walk through a link that the server cannot read, and says when the walker arrived.
- [x] AC10: An organizer can create, edit and delete a mapathon; helpers can check its streets; disagreements can be settled.
- [x] AC11: An officer sees only their area, can plan, update and close repairs, and can download CSV evidence and print it or save it as a PDF.
- [x] AC12: Moderators review reports and photos; admins manage roles, areas and problem kinds; every such action is in the activity log.
- [x] AC13: Every form validates on the client and the server, uses antiforgery tokens and Post-Redirect-Get, and says plainly what went wrong or right.
- [ ] AC14: Every screen works at 390 px and 1440 px, in light and dark, in English and Filipino, with a keyboard, and has no serious accessibility findings.
- [x] AC15: NUnit tests cover the rules that matter (confirming reports, permissions, repairs, mapathon agreement, Hatid expiry, validation) and pass.
- [ ] AC16: Saved areas and the last map view open without a signal.
