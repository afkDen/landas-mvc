# Building a page

Start the app in Development and open `/dev/ui`. It shows every part below in all its states.

## The basics

- Use ordinary Bootstrap classes: `btn btn-primary`, `card`, `alert`, `table`, `badge`, `list-group`. `css/landas.css` gives them the LANDAS look in every theme.
- Colours and sizes live in `css/tokens.css`. Use `var(--ink)` or `var(--s4)`, never a colour of your own.
- One `btn-primary` per page. It is the main thing to do there.
- Titles and paragraphs have no space around them. Space comes from the layout: `ls-col`, `ls-section`, `vstack gap-3`.
- No `style="..."` and no `<script>` with code inside a page. The security policy blocks both. Put them in a file.

A page with two columns on a desktop and one on a phone:

```html
@{ ViewData["Title"] = T["shell_saved_title"].Value; }
<div class="ls-page-inner">
    <header class="ls-page-head">
        <div>
            <a class="ls-back" href="~/you"><icon name="back" kind="bold" />@T["shell_you_title"]</a>
            <h1>@T["shell_saved_title"]</h1>
            <p>@T["shell_saved_lead"]</p>
        </div>
    </header>
    <div class="ls-grid ls-grid-2">
        <section class="ls-section" aria-labelledby="places"><h2 id="places">...</h2> ... </section>
        <div class="ls-col"> ... </div>
    </div>
</div>
```

A short task, such as signing in, sits in one card in the middle:

```html
<div class="ls-focus"><section class="ls-focus-card" aria-labelledby="t"><h1 id="t">...</h1> ... </section></div>
```

## Layouts

| Layout | Use it for | Options |
|---|---|---|
| `_Layout` (the default) | Every page with words, lists or forms | `ViewData["HideNav"] = true` hides the phone's bottom bar during a task. Sections: `Head`, `Scripts`. |
| `Layout_Map` | A page where the map fills the screen | The body is the map. `@section Panel` holds the words beside it: a panel on a desktop, a sheet on a phone. `@section PanelFoot` keeps the main button in view. |

Load the map with `<script type="module" src="~/app/screens.js"></script>`, without `asp-append-version`. Its other files import it by that name, and a second address would start it twice.

An area gets a second line of tabs when it has its own `Views/Shared/_AreaTabs.cshtml`:

```html
<nav class="area-bar" aria-label="@T["..."]">
    <p class="area-bar-title">@T["..."]</p>
    <div class="area-tabs">
        <a href="~/console" active-for="/console$">@T["..."]</a>
        <a href="~/console/barriers" active-for="/console/barriers">@T["..."]</a>
    </div>
</nav>
```

`active-for` marks the link as the current page on that path and below it. A `$` at the end means that path only.

## Parts

Icon. Names are the `i-...` ids in `wwwroot/icons/sprite.svg`. Kinds are `line`, `bold`, `tint` and `duo`. Add `label` only when no words stand beside it.

```html
<icon name="report" kind="bold" />
```

Rows in a card. Tones are `ok`, `warn` and `jade`. Leave out `href` for a row that is not a link.

```html
<ul class="ls-card ls-rows">
    <row-link href="@Url.Action("Details", new { id = place.Id })" icon="saved" tone="ok" title="@place.Name" sub="@place.Note">3</row-link>
</ul>
```

Notice. Tones are `info`, `success`, `warning` and `danger`.

```html
<notice tone="warning" title="@T["..."]">@T["..."]</notice>
```

Empty list. The turtle can be `idle`, `sleeping`, `thinking`, `explaining`, `success` or `empty`. The object can be `saved`, `report`, `download`, `check-street` or `mapathon`. Add `large` when the whole page is empty.

```html
<empty-state title="@T["shell_saved_empty_title"]" object="saved">
    <p>@T["shell_saved_empty_body"]</p>
    <a class="btn btn-link" href="~/">@T["shell_saved_empty_action"]</a>
</empty-state>
```

Form field: label, hint, control and message in one. Other attributes go on the control.

```html
<field asp-for="Name" hint="@T["..."]" autocomplete="off" />
<field asp-for="Note" rows="3" />
<field asp-for="KindId" items="Model.Kinds" placeholder="@T["..."]" />
<field asp-for="IsHome" />
```

A yes or no value becomes a switch. A whole form:

```html
<form method="post" asp-action="Create" class="form-page">
    <div asp-validation-summary="ModelOnly"></div>
    <field asp-for="Name" />
    <button type="submit" class="btn btn-primary">@T["ui_save"]</button>
</form>
@section Scripts { <partial name="_ValidationScriptsPartial" /> }
```

Delete page. The form posts with an antiforgery token. Put the row version between the tags.

```html
<div class="ls-focus">
    <confirm-delete title="@T["..."]" body="@T["..."]" action="@Url.Action("Delete", new { id = Model.Id })" keep-href="~/saved">
        <input type="hidden" asp-for="RowVersion" />
    </confirm-delete>
</div>
```

Page links under a long list. They keep the search in the address and set `?page=`.

```html
<partial name="_Pager" model="new PagerPage(Model.Page, Model.PageCount)" />
```

## Messages after a form

Set one of these before the redirect. The layout shows it on the next page and screen readers hear it. The value is a key, or a finished sentence.

```csharp
TempData["Success"] = "ui_settings_saved";   // also "Info" and "Error"
TempData["Success"] = text["saved_added", new { name }].Value;
```

## Words in English and Filipino

Add each text to both `Resources/en.json` and `Resources/fil.json`, next to keys with the same beginning. A test fails when a key or an input is missing in one of them.

- In a view: `@T["ui_page_of", new { page = 2, count = 5 }]` fills `{page}` and `{count}`.
- In a controller or service: take `IStringLocalizer text` in the constructor.
- A text that changes with a number: `{ "by": "count", "0": "None yet.", "one": "1 street.", "other": "{count} streets." }`.
- In a form class: `[Display(Name = "key")]` and `ErrorMessage = "key"`. The common rules already have a plain message, so `[Required]` alone is enough.
- Dates: `time.ToPhilippineDate()` and `time.ToPhilippineDateTime()` turn stored UTC time into Philippine time.
