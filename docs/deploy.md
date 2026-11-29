# Deploy

NixOS host (`163.5.53.47`) running one realm, `Altay` (`5816`). Every push to `main` that
passes CI deploys it. There is no test server; try things locally.

Runs: `Fetih.Account` (`9960`), `Fetih.Game` (`5816`, RPC `5817`), `Fetih.Web`
(`127.0.0.1:5820`), MariaDB (Unix socket only, one `fetih` user), Caddy (`80`, `443`). All
three servers run as the `fetih` user. Open ports: `22`, `80`, `443` (TCP+UDP), `9960`,
`5816`. Logs: `/var/log/fetih/<server>/`, kept 90 days.

## How a push deploys

CI's `deploy` job runs `ssh root@163.5.53.47 <commit>`. The `DEPLOY_KEY` secret is a key
that can only run `deploy/nix/deploy.nix`'s script, which runs
`nixos-rebuild switch --flake github:erkenms/fetih/<commit>#fetih`. That restarts only the
services whose package or unit changed.

- Restarting `fetih-game` always gives players a 60s countdown first (`ExecStop`).
- `fetih-client` rebuilds the client, web assets and patches, then uploads the patches to R2
  (`fetih-indir`), only when their inputs change (`inputs` in `deploy/nix/client.nix`).
- Studio is read-only. Edit data locally, then commit and push.
- Deploy by hand: `ssh root@163.5.53.47 nixos-rebuild switch --flake github:erkenms/fetih/<commit>#fetih`.

Set up the CI key once (keep the private key only in GitHub):

```bash
ssh-keygen -t ed25519 -N '' -C fetih-ci -f /tmp/fetih-ci && mv /tmp/fetih-ci.pub deploy/nix/ci.pub
gh secret set DEPLOY_KEY < /tmp/fetih-ci && rm /tmp/fetih-ci
gh variable set DEPLOY_KNOWN_HOSTS --body "$(ssh-keyscan -t ed25519 163.5.53.47)"
```

Commit `ci.pub` and deploy by hand once so the host accepts the key. Until
`DEPLOY_KNOWN_HOSTS` is set, CI skips the deploy.

## Secrets (`deploy/secrets.sh`)

Keep only in iCloud Passwords (never on disk or in git). `deploy/secrets.sh` prompts with hidden
input and streams each secret over SSH into `/var/lib/fetih/secrets/` (`root`, `0400`):

- `r2`: `R2 Access Key ID` and `R2 Secret Access Key` (S3 credentials for `fetih-r2`; endpoint/bucket are in `deploy/nix/r2.nix`)
- `admin`: first admin email and temporary password (change after first login)

Upload the pinned client archives once, then push secrets anytime:

```bash
./deploy/upload-client-base.sh
./deploy/secrets.sh 163.5.53.47        # or r2|admin
```

## Patches (`indir.fetihoyun.com`)

R2 bucket `fetih-indir`, public through its custom domain `indir.fetihoyun.com`: `Fetih.exe`,
`manifest.json`, `manifests/`, `objects/`. Never put anything private in it; backups go to
`fetih`. The R2 token needs read/write on both buckets. `systemctl start fetih-indir` uploads
`/var/lib/fetih/client/patch` (its `download/Fetih.exe` goes to the root).

## Backups and restore

R2 lifecycle rules: expire `backups/hourly/` after 2 days, `backups/daily/` after 14 days.
`fetih-backup-hourly` dumps `fetih_account` + `fetih_game` to `<time>/db.sql.gz`;
`fetih-backup-daily` (04:00) adds `audit.tar.zst` (`*-audit-*.jsonl`). Restore into a scratch
schema to verify:

```bash
rclone copyto r2:fetih/backups/hourly/<time>/db.sql.gz /tmp/restore.sql.gz
mariadb -e "CREATE DATABASE restore_scratch;"
zcat /tmp/restore.sql.gz | sed 's/`fetih_game`/`restore_scratch`/g; s/`fetih_account`/`restore_scratch`/g' | mariadb restore_scratch
mariadb -e "SHOW TABLES FROM restore_scratch; DROP DATABASE restore_scratch;"
```

## Emergencies

Boot the previous NixOS generation from the provider console, or run
`nixos-rebuild switch --rollback` over SSH. A failed switch leaves the old generation running.
