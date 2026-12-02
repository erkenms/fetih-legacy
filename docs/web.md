# Web pages

Razor Pages in `src/Fetih.Web`, rendered on the server, Turkish text written in the page.
Copy Broadcasts: `Pages/Admin/Broadcasts/`.

## A page

- `Index.cshtml` shows, `Index.cshtml.cs` loads (`OnGet`) and acts (`OnPost…`). The work is a
  service in `Features/` (`BroadcastService`). The folder is the URL. Public URLs and query
  names are Turkish (`/siralama?sayfa=2`); admin URLs stay English.
- A button is `<form method="post" asp-page-handler="Delete">` (always `asp-page-handler`:
  it adds the anti-forgery token). The handler acts, then
  `this.Flash("Duyuru silindi."); return this.RedirectToPage();` (`FlashError` for failures).
- Wrong input: reload the data and `return this.Page()` with the error, so the form keeps it.
- Times: `WebTime` (Turkey's time on the page, UTC in the database).
- Don't catch `GameOfflineException`: a GET shows the red "oyun sunucusu kapalı" box, a POST
  comes back with that flash. `NotFound()`/`Forbid()` render `Pages/Hata`.

## Permissions

`/admin` needs `AdminArea`; signed out goes to `/?donus=…`, where the panel on the left signs
in (it posts to `/giris`, which has no page). More is `[Requires]`, on the page model (all its GETs)
and on **every** `OnPost…` (`PagesTests` fails without it):

```csharp
[Requires(Permission.Moderate)]
public async Task<IActionResult> OnPostDeleteAsync(uint id)
```

`[Requires]` alone: any signed-in user. `[AllowAnonymous]` pages are exempt. Checks on the
target (rank, ownership) go in the handler. Hide buttons with `User.Has(...)`.

## Pieces

- `<panel title="…" icon="2000247">` (icon from `/assets/icons/items/`),
  `<big-button kind="gold|red" href>`, `<pager page pages>` (`?sayfa=N`, `name` for another),
  `<item-icon item="@id">` (`entry="@item"` for a character's item, with its plus and sockets).
- A character in the client's own windows: `GameSheet.For(...)` and the `_GameStage`, `_GameBags`
  partials in `Pages/Shared/Game/` (art from `/assets/ui/`, places from the client's
  `ini/GUI.ini`, "Game windows" in `site.css`, `game.js`). The admin player page edits it,
  Hesabım only shows it. The equipment page shows the character in its gear, drawn from the
  asset build's `players/` by `/look/player.png` (`Features/Looks/PlayerLooks.cs`); a drag or
  the arrow keys turn it through the client's 8 directions (`game.js`).
- Plain `<table class="grid">`, `<button>` (`class="plain"` for the quiet one), `.form-row`,
  tabs as `<nav class="tabs"><a class="on" href="?sekme=…">`, `<span class="tag good">`.
- `<dialog id="x">` opened by `data-dialog="x"`, closed by `data-close`, reopened after a
  failed post with `class="open"`. Dangerous forms or buttons: `data-confirm="… silinsin mi?"`.
- htmx swaps a piece of the page: `hx-get="@Url.Page("Index", "Queue")"` →
  `OnGetQueueAsync` → `this.Partial("_Queue", this)`. Tabs and pagers that should stay in
  place: `hx-boost` with `hx-select`/`hx-target` on the piece (`Siralama`). The right column
  polls its own page: `/admin/status`, `/durum` (`hx-trigger="every 5s"`). `data-clock` and
  `data-until` tick in `site.js`.
- CSS: `wwwroot/css/site.css` (shared) and `admin.css`, by what a thing is, not by page. No
  `<style>` blocks. Script: `wwwroot/js/site.js`; a page that needs more gets
  `wwwroot/js/<page>.js`.

## Tests

`fixture.SignInAsync(...)`, then `WebFixture.PostFormAsync(...)` (it fetches the token). Test the
403 for a player and each action: `BroadcastsPageTests`.

`cd src/Fetih.Web && dotnet watch`, open `:5820`.
