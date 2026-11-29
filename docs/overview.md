# Overview

Conquer Online server for the 5619 client.

| Where | What |
|---|---|
| `src/` | Servers: `Fetih.Account` (login, `:9960`), `Fetih.Game` (world, `:5816`, RPC `:5817`), `Fetih.Web` (site and admin, `:5820`). Plus libraries and the test client. |
| `tests/` | .NET tests |
| `client/`, `tools/build.cs` | Build the playable client with the launcher (`Fetih.Launcher`), web assets, patches |
| `sql/` | Schemas and `migrations/` (applied at startup) |
| `deploy/` | Ubuntu server setup, deploy, backup, and client publish scripts |

## Run

Everything runs natively; no containers. MariaDB from Homebrew, with the `root`/`password`
login the `.config` files and tests use:

```bash
brew install mariadb && brew services start mariadb
mariadb -e "ALTER USER root@localhost IDENTIFIED VIA unix_socket OR mysql_native_password USING PASSWORD('password')"
```

Then each server in its own terminal (`dotnet watch` restarts on code changes):

```bash
dotnet watch --project src/Fetih.Account
dotnet watch --project src/Fetih.Game
dotnet watch --project src/Fetih.Web
dotnet watch --project tools/Fetih.Studio   # local visual editor (:5830), not deployed
dotnet test Fetih.slnx
dotnet run tools/build.cs all --ip <ip> --url <site> --patch-url <patch host>   # client, web assets, patches
```

The baseline `Altay` realm points at `172.16.60.1`, the Mac as the Windows VM sees it.
Settings: `.config` files, or env like `FETIH_GAME_Database__Hostname=db`. Logs and 5-minute
player activity telemetry go to one SQLite WAL database (`logs.db`), viewable at `/admin/logs`
and `/admin/antibot`; console/journald only prints errors.

## Database

- Schema change → new `sql/migrations/<game|account>/NNNN-name.sql`. Never edit an applied one
  or the baselines.
- Never pipe `.sql` into the DB by hand (it wiped every account once). Compare schemas with
  `SHOW CREATE TABLE`.

## How the game behaves

Strongest first:

1. Help pages: `~/Developer/co_help_files/` (`INDEX.md`). Not in this repo.
2. Strings: `iconv -f GBK -t UTF-8 _CLIENT/co_5619/ini/Cn_Res.ini | grep -i <word>`
3. Data files: `_CLIENT/co_5619/ini/`. If one holds the numbers, read it (like `Shop.dat`).
4. Binaries: [client-notes.md](client-notes.md)
5. Other emulators, ideas only: `~/Developer/Albetros1.1`, `~/Developer/worldconqueronline`

5619 does most item and NPC features through NPC dialogs, not later-patch windows.

## More

- [deploy.md](deploy.md): public server
- [launcher.md](launcher.md): `Fetih.exe`, and testing it from a Windows VM
- [web-style.md](web-style.md): the site's look
- [web.md](web.md): how a web page is built (Razor Pages)
- Feature backlog: issues ([NPCs](https://github.com/erkenms/fetih/issues/105), [quests](https://github.com/erkenms/fetih/issues/106))
