# Deploy

Single hand-configured Ubuntu 24.04 VPS running `Fetih.Account` (`9960`), `Fetih.Game`
(`5816`, RPC `5817`), `Fetih.Web` (`127.0.0.1:5820`), SQLite WAL databases in `/var/lib/fetih/`,
and Caddy (`80`, `443`). Open ports: `22`, `80`, `443` (TCP+UDP), `9960`, `5816`.

## Setting up a fresh Ubuntu box (once)

1. Packages and firewall:
   ```bash
   apt update && apt install -y sqlite3 caddy rclone rsync ufw zstd
   ufw allow 22/tcp && ufw allow 80/tcp && ufw allow 443 && ufw allow 9960/tcp && ufw allow 5816/tcp && ufw enable
   ```
2. User and folders:
   ```bash
   useradd --system --home-dir /opt/fetih --shell /usr/sbin/nologin fetih
   install -d -o fetih -g fetih /opt/fetih/{account,game,web,data,client,assets} /var/lib/fetih/web-keys
   ```
3. Caddy (`/etc/caddy/Caddyfile`):
   ```caddy
   fetihoyun.com {
       encode zstd gzip
       reverse_proxy 127.0.0.1:5820
   }
   ```
4. Runtime env (`/etc/fetih/env`, `root:fetih` `0640`). Paths come from the configs
   `deploy.sh` ships; env vars still override them.
   - `FETIH_ACCOUNT_Realm__GameIPAddress=<ip>`
   - `FETIH_WEB_Web__SecureCookies=true`, `FETIH_WEB_Web__ForwardedHeaders=true`
5. Lost game packets resent every RTO instead of doubling (a lost jump echo stalls jumps for
   seconds otherwise):
   ```bash
   echo "net.ipv4.tcp_thin_linear_timeouts = 1" > /etc/sysctl.d/90-fetih.conf && sysctl -p /etc/sysctl.d/90-fetih.conf
   ```
6. Create 3 systemd units (`fetih-account`, `fetih-game`, `fetih-web`) running as `fetih` with
   `EnvironmentFile=/etc/fetih/env` and `ExecStart=/opt/fetih/<svc>/Fetih.<Svc>`. For
   `fetih-game`, use `ExecStop` to call `/opt/fetih/web/Fetih.Web shutdown-game 127.0.0.1 5817 60 "Sunucu güncelleniyor"` before exiting.

First admin account (once):

```bash
sudo -u fetih /opt/fetih/account/Fetih.Account create-account <email> <password>
sudo -u fetih sqlite3 /var/lib/fetih/account.db "UPDATE account SET AuthorityID = 5 WHERE Email = '<email>'"
```

Players can't pick `[GM]` names. Make the character in game (11 letters max, names cap at 15),
log out, then:

```bash
sudo -u fetih sqlite3 /var/lib/fetih/game.db "ATTACH '/var/lib/fetih/account.db' AS a; UPDATE character SET Name = Name || '[GM]' WHERE AccountID = (SELECT AccountID FROM a.account WHERE Email = '<email>') AND length(Name) <= 11; SELECT changes();"
```

`0` means the name is too long or the email is wrong. Only safe on a fresh character: guild,
friend and spouse lists keep the old name.

## Deploy

Copy `deploy/env.example` to `deploy/.env` (gitignored) with `DEPLOY_HOST`, `R2_ACCESS_KEY_ID`,
and `R2_SECRET_ACCESS_KEY`, then:

```bash
./deploy/deploy.sh               # everything; game staged for its 04:00 restart
./deploy/deploy.sh --now         # urgent fix: restarts game immediately too
./deploy/deploy.sh --maps all    # also renders map tiles (slow the first time)
./deploy/deploy.sh --code        # binaries and data only
```

One script, one order, so the servers never run ahead of what they read:

1. Builds the client, web assets and launcher patches (`tools/build/build.cs all`,
   incremental, so seconds when nothing changed) and publishes self-contained `linux-x64`
   binaries for all three servers.
2. Uploads the client's `ini/` and `map/` to `/opt/fetih/client`, the web assets to
   `/opt/fetih/assets`, and the patches and `Fetih.exe` to R2 (`fetih-indir`, served as
   `indir.fetihoyun.com`).
3. Uploads the binaries and `data/` to `/opt/fetih/`, restarts `fetih-account` and `fetih-web`.
   `fetih-game` picks up the staged binary on its daily `04:00` restart, or now with `--now`
   (or from `/admin/server`).

A push to `main` does the same on GitHub: it fetches the client sources from the private R2
bucket `fetih` (`client-base/`, `./deploy/sources.sh`, cached between runs) and runs `deploy.sh`. It needs
secrets `DEPLOY_KEY`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` (a key for `fetih-indir` and
`fetih`) and variables `DEPLOY_HOST`, `DEPLOY_KNOWN_HOSTS`; raise `SOURCES_VERSION` after
a new `./deploy/sources.sh push`. Without the sources (or with `--code`) it ships code only.

## Backups

`fetih-backup.timer` runs `/opt/fetih/backup.sh` hourly: `account.db` and `game.db` to the R2
bucket `fetih` under `backups/hourly/`, the day's first also under `backups/daily/`. The bucket's
lock and rules keep and expire them. Its key is `/etc/fetih/r2.env`, which `deploy.sh` writes;
without it the timer's runs are skipped (`journalctl -u fetih-backup`).
