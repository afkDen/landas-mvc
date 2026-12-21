# Map screens

The map, search, place and station pages, route finder and walking guidance of LANDAS, in TypeScript. `npm run build` writes them to `src/Landas.Web/wwwroot/app`. That folder is committed, so the web app runs without Node.

## Work on it

```
cd client
npm ci
npm run dev        # builds again after every change; run the web app beside it
npm test
npm run lint
npm run build      # types, then the files to commit
```

Commit the built files together with the source. CI builds them again and fails when they differ.

`.env` names the address of the map data (`VITE_DATA_BASE_URL`). To try your own data, put another address in `.env.local`, and remove it before the build you commit. A new address must also be allowed in `Services/Security/SecurityHeaders.cs`.

## Put a map in a page

Every page with a map needs the head partial once:

```html
@section Head { <partial name="_MapHead" /> }
```

It writes the page context (see below) and loads the screens. Then add one or more hosts. Names in `data-props` are the `name` attributes of your form fields: `Latitude` for `asp-for="Latitude"`.

In Development, `/dev/ui/map-parts` shows all three parts working.

### `pick`: choose a spot

```html
<form method="post" asp-action="Create">
    <input type="hidden" asp-for="Latitude" />
    <input type="hidden" asp-for="Longitude" />
    <input type="hidden" asp-for="Street" />
    <div data-landas-screen="pick" data-props='{"lat":"Latitude","lng":"Longitude","street":"Street"}'></div>
    <span asp-validation-for="Latitude"></span>
</form>
```

| Prop | Meaning |
|---|---|
| `lat`, `lng` | Fields for the spot, six decimals with a point. Empty until a spot in the Philippines is chosen |
| `street` | Optional field for the name of the nearest street, such as "Quezon Boulevard". It is not a street key like `w123:0-5` |
| `near` | Optional `{"lat":14.58,"lng":120.98}`: where the map opens when the fields are empty |

Fields that already hold a spot are shown (edit pages). Otherwise the part reads `#lat=14.58262&lng=120.98452` from the address. The map uses `/reports/create#lat=…&lng=…&kind=flooding&what=…` for a new report, so the spot does not reach the server before the form is sent. `kind` and `what` are for your own script.

Tap the map, drag it under the pin, use the arrow keys (Shift for small steps), press "Use my location" or type the numbers.

### `area`: draw an area

```html
<input type="hidden" asp-for="AreaGeoJson" />
<div data-landas-screen="area" data-props='{"input":"AreaGeoJson","near":{"lat":14.5987,"lng":120.9835},"maxKm2":5}'></div>
```

| Prop | Meaning |
|---|---|
| `input` | Field for the area: `{"type":"Polygon","coordinates":[[[120.98,14.58],[120.99,14.58],[120.99,14.59],[120.98,14.58]]]}`, longitude first, one closed ring against the clock |
| `near` | Optional: where the map opens when there is no area yet |
| `maxKm2` | Optional largest size, 100 when left out |
| `outline` | Optional GeoJSON geometry drawn underneath, such as the city the area must stay in |

The field is empty while the drawing has fewer than three corners, crosses itself or is too large. Check it again on the server.

### `view`: look at places

```html
<div data-landas-screen="view" data-props='{"items":[{"id":"7f3a","lat":14.5987,"lng":120.9835,"tone":"warn"}]}'></div>
<ul class="ls-card ls-rows">
    <li><a class="ls-row" href="/console/barriers/7f3a" data-map-id="7f3a">...</a></li>
</ul>
```

| Prop | Meaning |
|---|---|
| `items` | Things to show. A point has `lat` and `lng`; a line or area has a GeoJSON `geometry`. `tone` is `plain`, `warn` or `ok` |
| `url` | Instead of `items`: an address of this site that answers `{"items":[…]}` |
| `fill` | `true` fills the page body of `Layout_Map` |

An element with `data-map-id` belongs to the item with that id. Focus or a click there shows the item, and a tap on the map moves to the row. The chosen row gets the class `is-on`. Write `data-props="@json"` when the value comes from C#; Razor escapes the quotes.

### `walk`: follow a shared walk

Used by the Hatid pages. It takes no `data-props`, because the walk is opened in the browser and must not be written into the page by the server. A script sets it on the host and says so, also after each new position:

```js
host.walk = { line: [[120.98, 14.58], [120.99, 14.59]], at: { lon: 120.985, lat: 14.585 }, names: { start: 'Start', to: 'Quiapo Church', walker: 'Ana' }, label: 'Map of the walk' };
host.dispatchEvent(new Event('hatid:walk'));
```

`at` is null before the first position. The marks are styled in `wwwroot/css/hatid.css`.

When no map can be shown, `pick` and `area` offer number fields and `view` points to the list. So always list the items on the page too.

### `areas`: maps without a signal

`<div data-landas-screen="areas"></div>` on `/offline` lists the areas saved on this phone and saves new ones. It has no props. `ARCHITECTURE.md` explains the caches behind it.

## Links into the map

| Address | Opens |
|---|---|
| `/?find=1` | The search |
| `/#17/14.58262/120.98452` | The map at zoom 17 on this spot |
| `/place/{id}?name=Quiapo+Church&kind=place_of_worship&at=14.59882,120.98379` | A place. The map data has no list of every place, so the link carries the name and spot. `id` is the search id, or anything for a spot of your own |
| `/plan?to={id}&name=…&kind=…&at=…` | The planner, with this place as the goal |
| `/station/{slug}` | A train station, such as `lrt1-carriedo` |

## Page context

`Views/Shared/_MapContext.cshtml` writes this block. `src/app/context.ts` reads it.

```json
{
  "user": { "name": "ana" },
  "language": "fil",
  "theme": "auto",
  "needs": {
    "base": "wheelchair",
    "own": {
      "id": "custom:8a1c", "name": "My chair", "base": "wheelchair", "missingData": "cautious",
      "limits": { "maxInclinePermille": 60, "minWidthCm": 90, "maxKerbMm": 20, "stairsAllowed": false, "speedMps": 0.9 }
    }
  },
  "savedPlaces": [
    { "id": "saved-41d0", "name": "Bahay", "kind": "pin", "area": "Quiapo, Manila", "lon": 120.98, "lat": 14.59, "shortcut": "home" }
  ],
  "antiforgeryToken": "…"
}
```

`user` and `needs` are null without an account, and `own` is null when a ready-made set is in use. `base` is `standard`, `wheelchair`, `cane_senior`, `blind_low_vision` or `ligtas_night`. A limit of null means no limit.

Someone without an account keeps their needs on the device, under `landas.profile.active.v1` in local storage: `{"id":"wheelchair","saved":[]}`. For their own limits, `saved` holds an object like `own` above and `id` names it.

## What the screens ask the server for

Every write sends the token in the `RequestVerificationToken` header. Errors are problem details; `detail` is shown to the walker. Until an address answers, the screens leave that part out.

`GET /api/reports?cell=145_1209` lists live problems in one square of 0.1 degrees. Times are left out on purpose. `hazard` is `blocked_sidewalk`, `broken_surface`, `no_curb_ramp`, `flooding`, `construction` or `light_out`.

```json
{ "reports": [ { "id": "7f3a", "hazard": "flooding", "lasting": false, "confirmed": true, "lon": 120.9835, "lat": 14.5987 } ] }
```

`GET /api/reports/{id}` answers one of them with `yours`, which is true for the signed-in walker's own report.

`POST /api/reports/{id}/votes` answers "Was it still there?" after a walk, with the one position closest to the problem. `answer` is `yes` or `no`:

```json
{ "answer": "yes", "lon": 120.9835, "lat": 14.5987 }
```

`GET /api/stations/{slug}/status` lists elevators and other equipment by id. `status` is `working`, `out_of_order` or `unknown`; `source` is `walker`, `venue_manager` or null. `kind` (`elevator`, `escalator`, `ramp`, `toilet`) and `label` let the page list equipment that its own station list does not have. `canReport` shows the "Is it working?" buttons, which send `{"status":"working"}` to `POST /api/stations/{slug}/facilities/{id}/report`.

```json
{
  "facilities": {
    "elevator-1": { "kind": "elevator", "label": "North side", "status": "working", "updatedAt": "2026-12-21T02:00:00Z", "plannedFrom": null, "plannedUntil": null, "source": "walker" }
  },
  "canReport": true
}
```

`GET /api/weather?cell=145_1209` says if it rains there. `rain` is null and `source` is `none` when nobody knows. Implement `IAreaNoticeSource` to add notices and reported floods.

```json
{
  "cell": "145_1209", "rain": true, "heavy": false, "source": "weather", "observedAt": "2026-12-21T10:00:00+00:00",
  "override": null, "floods": [ { "lon": 120.9836, "lat": 14.5988 } ]
}
```

With an active notice, `source` is `override` and `override` is `{"mode":"flood","by":"lgu","until":"2026-12-21T13:00:00+00:00"}`. `mode` is `rain`, `typhoon` or `flood`; `by` is `lgu` or `moderator`.
