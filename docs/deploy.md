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
./deploy/deploy.sh        # stages game for 04:00 restart; restarts account & web now
./deploy/deploy.sh --now  # urgent fix: restarts game immediately too
```

Publishes self-contained `linux-x64` binaries for all three servers, `rsync`s them plus
`data/` to `/opt/fetih/`, and restarts `fetih-account` + `fetih-web`. `fetih-game` picks up
the staged binary on its daily `04:00` maintenance restart (`systemctl restart fetih-game` via
cron or systemd timer), or immediately with `--now` (or from `/admin/server`).

To auto-deploy on push to `main`, set `DEPLOY_KEY` (secret), `DEPLOY_HOST`, and
`DEPLOY_KNOWN_HOSTS` (variables) in GitHub.

## Client & patches (`indir.fetihoyun.com`)

```bash
./deploy/publish-client.sh
```

Builds client, web assets, and patches locally using `deploy/.env`, syncs maps + web assets to
the VPS, and uploads patches + `Fetih.exe` to R2 (`fetih-indir`).

## Backups

Add `/etc/fetih/r2.env` (`R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`) and run
`/opt/fetih/backup.sh` hourly via cron or systemd timer.
