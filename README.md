# LANDAS

LANDAS is a walking navigation web app for the Philippines. It plans walks around what a person needs, such as no stairs or a wide sidewalk, and it says so when nobody has checked a street yet.

Walkers can report problems on the street, and others who pass by confirm them. City officers see the confirmed problems in their area and plan repairs.

LANDAS is finished for the course. [SPEC.md](SPEC.md) lists every feature, and a ticked box means someone has tried it in a browser.

## What it looks like

On a phone, from the left: the map home, a planned walk to Quiapo Church, the form for reporting a problem, and the map at night, which marks the streets that have lights.

<p>
  <img src="docs/pictures/phone-map.jpg" width="200" alt="The map home on a phone, centred on the walker in Manila, with a search box and the nearest stations below">
  <img src="docs/pictures/phone-route.jpg" width="200" alt="A planned walk from Ermita to Quiapo Church on a phone, with the easiest route in blue and the balanced route listed below">
  <img src="docs/pictures/phone-report.jpg" width="200" alt="The report form on a phone with Flooding chosen and a pin on the map near General Malvar Street">
  <img src="docs/pictures/phone-night.jpg" width="200" alt="The map home on a phone at night, with a dark map and dots on the lit streets">
</p>

On a computer the route planner sits beside the map. City officers get a console for their area.

| Route planner | City officer console |
|---|---|
| ![The route planner on a desktop, with three ways to Quiapo Church listed beside a map of Manila](docs/pictures/desktop-plan.jpg) | ![The city officer console for Demo City, with counts of barriers and repairs and a list of areas with reports](docs/pictures/desktop-console.jpg) |

## What you need

- .NET 10 SDK
- SQL Server LocalDB, which comes with Visual Studio (the "Data storage and processing" workload) or as a [separate download](https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb)
- Node.js, only if you want to change the map screens in `client/`

## Run it

In Visual Studio, open `Landas.sln`, set `Landas.Web` as the startup project and press F5.

From a terminal:

```bash
git clone https://github.com/afkDen/landas-mvc.git
cd landas-mvc
dotnet user-secrets set "Demo:Password" "<a password of 10 or more characters>" --project src/Landas.Web
dotnet run --project src/Landas.Web
```

Then open <http://localhost:5044>. The first start takes a little longer: it creates the database and fills it with areas, stations and a small demo city.

The password is for the demo accounts: `demo_walker`, `demo_helper`, `demo_organizer`, `demo_moderator`, `demo_officer`, `demo_venue` and `demo_admin`. Without it the app still runs, but those accounts are not made.

To create the database yourself instead, run `dotnet tool restore`, `dotnet restore` and `dotnet ef database update --project src/Landas.Web`. That makes the empty tables; the app fills them when it starts.

The connection string is in `src/Landas.Web/appsettings.json`. To use another SQL Server, set `ConnectionStrings__DefaultConnection` as an environment variable. To look at the data, connect SSMS to `(localdb)\MSSQLLocalDB`.

The app answers only on `localhost`. To host it somewhere else, change these settings in `appsettings.json` or as environment variables:

| Setting | What to put there |
|---|---|
| `AllowedHosts` | The host name of the site |
| `Passkeys__Domain` | The same name. Passkeys made for another name stop working |
| `ForwardedHeaders__KnownProxies__0` | The address of the proxy in front of the app, if there is one. Without it all visitors count as one address |

## Without internet

The full ZIP of a release has a folder `map-data` with the map, search and walking routes of Metro Manila and Cebu City. LANDAS finds that folder when it starts and then takes the map from it, so nothing has to be downloaded. The rest of the country shows only from far away, and the app says so when you look at a place it does not have. The weather still needs internet.

To make the folder yourself, run `npm ci` in `client`, then `node scripts/cut-map-data.mjs` in the main folder, and start LANDAS again. It reads about 115 MB from the published map data. With `--areas` you choose other cities. To go back to the published map, rename or delete the folder. The setting `MapData:Folder` names another place for it. `ATTRIBUTION.txt` in the folder has the credits and licenses, so keep it with the data.

## Test it

```bash
dotnet test
```

The tests need SQL Server too. In Visual Studio they appear in Test Explorer. [Testing](docs/TESTING.md) lists the test groups and the whole journeys, and says how to run one group and how to make the HTML report and the coverage.

## Where things are

| Folder | What is in it |
|---|---|
| `src/Landas.Web` | The ASP.NET Core MVC app |
| `tests/Landas.Tests` | NUnit tests |
| `client` | TypeScript source of the map screens |
| `pipeline` | Python that turns OpenStreetMap into the map tiles, walking graph and search files |

The map data is rebuilt every week by the "Map data" workflow and served from GitHub Pages, so you never need to build it yourself. [Map data](docs/map-data.md) describes the layers and [data credits](docs/data-credits.md) lists the sources.

[ARCHITECTURE.md](ARCHITECTURE.md) explains how the parts fit together. [CONTRIBUTING.md](CONTRIBUTING.md) covers branches, commits and pull requests.

## License

LANDAS is free software under the [GNU AGPL, version 3](LICENSE) or later. Map data is from OpenStreetMap contributors under the ODbL.
