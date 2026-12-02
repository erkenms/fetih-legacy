# Overview

Conquer Online server for the 5619 client.

| Where | What |
|---|---|
| `src/` | Servers: `Fetih.Account` (login, `:9960`), `Fetih.Game` (world, `:5816`, RPC `:5817`), `Fetih.Web` (site and admin, `:5820`). Plus libraries and launcher. |
| `data/` | Game content (items, monsters, NPCs, shops, drops, quests) |
| `content/` | World, story and quest design by agents in stages ([README](../content/README.md)), and the generated toolbox |
| `tests/` | .NET tests |
| `client/`, `tools/build/` | Build the playable client with the launcher (`Fetih.Launcher`), web assets, patches |
| `tools/Fetih.Studio/` | Local visual editor for `data/` (`:5830`, not deployed) |
| `sql/` | Schemas and `migrations/` (applied at startup) |
| `deploy/` | Deploy (servers, client, assets, patches), backup, client sources in R2 |

## Run

Everything runs natively with zero external database services — account, game, and logs all live
in local SQLite WAL files under `.local/db/` (`account.db`, `game.db`, `logs.db`), created automatically on startup.
`./dev up` runs account, game and web under `dotnet watch` ([dev.md](dev.md)):

```bash
./dev up
./dev db                                    # copy of the live databases, one password for all
dotnet watch --project tools/Fetih.Studio   # local visual editor (:5830), not deployed
dotnet test Fetih.slnx
dotnet run tools/build/build.cs all --ip <ip> --url <site> --patch-url <patch host>   # client, web assets, patches
```

The baseline `Altay` realm points at `172.16.60.1`, the Mac as the Windows VM sees it.
Settings: `.config` files, or env like `FETIH_GAME_Database__Path=/var/lib/fetih/game.db`.
Logs and 5-minute player activity telemetry go to `logs.db`, viewable at `/admin/logs`
and `/admin/antibot`; console/journald only prints errors.

## Database

- Schema change → new `sql/migrations/<game|account>/NNNN-name.sql`. Never edit an applied one
  or the baselines.
- Never pipe `.sql` into a DB by hand. Inspect schemas with `sqlite3 game.db ".schema <table>"`.

## How the game behaves

Strongest first:

1. Help pages: `~/Developer/co_help_files/` (`INDEX.md`). Not in this repo.
2. Strings: `iconv -f GBK -t UTF-8 .local/client/co_5619/ini/Cn_Res.ini | grep -i <word>`
3. Data files: `.local/client/co_5619/ini/`. If one holds the numbers, read it (like `Shop.dat`).
4. Binaries: [client-notes.md](client-notes.md)
5. Other emulators, ideas only: `~/Developer/Albetros1.1`, `~/Developer/worldconqueronline`

5619 does most item and NPC features through NPC dialogs, not later-patch windows.

## More

- [design/vision.md](design/vision.md): where the game is going (progression, roles, beta); [design/quests.md](design/quests.md): the quest engine
- [dev.md](dev.md): the Mac's dev servers, reaching them from the phone, the agent loop
- [deploy.md](deploy.md): public server
- [launcher.md](launcher.md): `Fetih.exe`, and testing it from a Windows VM
- [web-style.md](web-style.md): the site's look
- [web.md](web.md): how a web page is built (Razor Pages)
- Feature backlog: issues ([NPCs](https://github.com/erkenms/fetih/issues/105), [quests](https://github.com/erkenms/fetih/issues/106))
