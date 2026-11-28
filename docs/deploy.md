# Deploy

NixOS host (`163.5.53.47`) that pulls and builds from git itself.

| Env | Realm | Port | Schema | Source |
|---|---|---|---|---|
| prod | Altay | 5816 | `fetih_game` | latest `v*` tag |
| test | Mihenk | 5826 | `fetih_game_test` | `main` (staff only) |

Shared: `Fetih.Account` (`9960`), MariaDB (Unix socket only), Caddy (`80`, `443`), Loki, Alloy,
Prometheus, Grafana (`/grafana/`, behind web sign-in). Open ports: `22`, `80`, `443` (TCP+UDP),
`9960`, `5816`, `5826`. App state lives under `/var/lib/fetih/` (infra services use their NixOS defaults).

## How updates deploy

GitHub pushes hit `https://fetihoyun.com/_deploy` (HMAC-SHA256 signed), which triggers
`fetih-deploy` immediately (it also runs once on boot). It runs `nixos-rebuild switch`, which restarts only the services whose package or unit changed.
Test services come from `main`; prod services from the latest `v*` tag, whose commit the deploy
writes to `/var/lib/fetih/deploy/prod.rev` (so the rebuild needs `--impure`).

- Restarting `fetih-prod-game` always gives players a 60s countdown first (`ExecStop`).
- A new tag also rebuilds + uploads the client/patches to R2 (`fetih-indir`) only when client,
  launcher, patch, or game-data inputs changed.
- Studio on test edits `/var/lib/fetih/studio/src/Fetih.Game/Data` live; `/admin/studio/changes`
  copies a `git apply --3way` command to commit and push.

## Secrets (`deploy/secrets.sh`)

Keep only in iCloud Passwords (never on disk or in git). `deploy/secrets.sh` prompts with hidden
input and streams each secret over SSH into `/var/lib/fetih/secrets/` (`root`, `0400`):

- `r2`: `R2 Access Key ID` and `R2 Secret Access Key` (S3 credentials for `fetih-r2`; endpoint/bucket are in `deploy/nix/r2.nix`)
- `discord`: Discord webhook URL
- `admin`: first admin email and temporary password (change after first login)
- `webhook`: GitHub webhook secret for `https://fetihoyun.com/_deploy` (`application/json`, push events)

Upload the pinned client archives once, then push secrets anytime:

```bash
./deploy/upload-client-base.sh
./deploy/secrets.sh 163.5.53.47        # or r2|discord|admin|webhook
```

## Patches (`indir.fetihoyun.com`)

R2 bucket `fetih-indir`, public through its custom domain `indir.fetihoyun.com`: `Fetih.exe`,
`manifest.json`, `manifests/`, `objects/`. Never put anything private in it; backups go to
`fetih`. The R2 token needs read/write on both buckets. `systemctl start fetih-indir` uploads
`/var/lib/fetih/client/patch` (its `download/Fetih.exe` goes to the root).

## Backups and restore

R2 lifecycle rules: expire `backups/hourly/` after 2 days, `backups/daily/` after 14 days.
`fetih-backup-hourly` dumps `fetih_account` + `fetih_game`; `fetih-backup-daily` (04:00) adds
`grafana.db` and `*-audit-*.jsonl`. Restore into a scratch schema to verify:

```bash
rclone copyto r2:fetih/backups/hourly/<file>.sql.gz /tmp/restore.sql.gz
mariadb -e "CREATE DATABASE restore_scratch;"
zcat /tmp/restore.sql.gz | sed 's/`fetih_game`/`restore_scratch`/g; s/`fetih_account`/`restore_scratch`/g' | mariadb restore_scratch
mariadb -e "SHOW TABLES FROM restore_scratch; DROP DATABASE restore_scratch;"
```

## Emergencies

Boot the previous NixOS generation from the provider console, or run
`nixos-rebuild switch --rollback` over SSH. A failed switch leaves the old generation running.
Rebuild by hand with `systemctl start fetih-deploy`, not a bare `nixos-rebuild` (prod needs
`--impure`).
