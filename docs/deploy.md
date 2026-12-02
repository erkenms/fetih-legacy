# Deploy

One Ubuntu VPS: `Fetih.Account` (`9960`), `Fetih.Game` (`5816`, RPC `5817`), `Fetih.Web`
(`127.0.0.1:5820` behind Caddy), SQLite in `/var/lib/fetih/`, binaries in `/opt/fetih/`.

## Shipping

A push to `main` deploys live: GitHub runs the tests, fetches the client sources from R2
(`./deploy/sources.sh`), and runs `./deploy/deploy.sh`. From the Mac the same script works:

```bash
./deploy/deploy.sh               # everything; the game takes its new binary at 04:00
./deploy/deploy.sh --now         # urgent fix: restarts the game now too
./deploy/deploy.sh --maps all    # also renders map tiles (slow the first time)
./deploy/deploy.sh --code        # binaries and data only
```

In this order, so a server never runs ahead of what it reads:

1. Builds the client, web assets and launcher patches (`tools/build/build.cs all`, incremental)
   and self-contained `linux-x64` binaries.
2. Uploads the client's `ini/` and `map/`, the web assets, and the patches and `Fetih.exe` to
   R2 (`fetih-indir`, `indir.fetihoyun.com`).
3. Uploads the binaries, `data/`, `backup.sh`, the units in `deploy/systemd/` and
   `/etc/fetih/r2.env`, then restarts account and web.

## Every day at 04:00

`fetih-daily` stops the game (players get the shutdown notice; it saves and exits), backs the
databases up to R2 `fetih/backups/daily/`, and starts the game on the binary the last deploy
staged. `fetih-backup` backs up the other hours to `backups/hourly/`. The bucket's lock and rules
keep and expire them; `journalctl -u fetih-daily -u fetih-backup` shows the runs.

## Settings

- `deploy/.env` (gitignored, from `deploy/env.example`): `DEPLOY_HOST`, `R2_ACCESS_KEY_ID`,
  `R2_SECRET_ACCESS_KEY` (a key for the buckets `fetih` and `fetih-indir`).
- GitHub: the same R2 secrets, `DEPLOY_KEY` (the server's `github-deploy` key) and variables
  `DEPLOY_HOST`, `DEPLOY_KNOWN_HOSTS`. Raise variable `SOURCES_VERSION` after
  `./deploy/sources.sh push`.
- Server: `/etc/fetih/env` (`root:fetih` `0640`): `FETIH_ACCOUNT_Realm__GameIPAddress=<ip>`,
  `FETIH_WEB_Web__SecureCookies=true`, `FETIH_WEB_Web__ForwardedHeaders=true`.

## A new server (once)

```bash
apt update && apt install -y sqlite3 caddy rclone rsync ufw zstd
ufw allow 22/tcp && ufw allow 80/tcp && ufw allow 443 && ufw allow 9960/tcp && ufw allow 5816/tcp && ufw enable
useradd --system --home-dir /opt/fetih --shell /usr/sbin/nologin fetih
install -d -o fetih -g fetih /opt/fetih/{account,game,web,data,client,assets} /var/lib/fetih/web-keys
# A lost jump echo would stall jumps for seconds with doubling resend timeouts
echo "net.ipv4.tcp_thin_linear_timeouts = 1" > /etc/sysctl.d/90-fetih.conf && sysctl -p /etc/sysctl.d/90-fetih.conf
```

`/etc/caddy/Caddyfile`:

```caddy
fetihoyun.com {
    encode zstd gzip
    reverse_proxy 127.0.0.1:5820
}
```

Write `/etc/fetih/env`, then `./deploy/deploy.sh --now`.

First admin: `sudo -u fetih /opt/fetih/account/Fetih.Account create-account <email> <password>`,
then `sudo -u fetih sqlite3 /var/lib/fetih/account.db "UPDATE account SET AuthorityID = 5 WHERE Email = '<email>'"`.

A `[GM]` name: players can't pick one, so make the character in game (11 letters at most),
log out, and:

```bash
sudo -u fetih sqlite3 /var/lib/fetih/game.db "ATTACH '/var/lib/fetih/account.db' AS a; UPDATE character SET Name = Name || '[GM]' WHERE AccountID = (SELECT AccountID FROM a.account WHERE Email = '<email>') AND length(Name) <= 11; SELECT changes();"
```

`0` means the name is too long or the email is wrong. Only on a fresh character: guild, friend
and spouse lists keep the old name.
