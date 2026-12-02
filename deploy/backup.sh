#!/usr/bin/env bash
set -euo pipefail

# DB backup to Cloudflare R2: hourly (fetih-backup), and `daily` with the game stopped at 04:00
# (fetih-daily). The bucket's lock keeps objects from being overwritten or deleted; its rules
# handle retention.
# Expects R2_ACCESS_KEY_ID and R2_SECRET_ACCESS_KEY in environment (/etc/fetih/r2.env, which
# deploy.sh writes).

R2_ENDPOINT="${R2_ENDPOINT:-https://c5d0a890b5bb2397e192cef5873bdd90.r2.cloudflarestorage.com}"
R2_BUCKET="${R2_BUCKET:-fetih}"

export RCLONE_CONFIG_R2_TYPE=s3
export RCLONE_CONFIG_R2_PROVIDER=Cloudflare
export RCLONE_CONFIG_R2_ACCESS_KEY_ID="$R2_ACCESS_KEY_ID"
export RCLONE_CONFIG_R2_SECRET_ACCESS_KEY="$R2_SECRET_ACCESS_KEY"
export RCLONE_CONFIG_R2_ENDPOINT="$R2_ENDPOINT"
export RCLONE_CONFIG_R2_REGION=auto
export RCLONE_CONFIG_R2_NO_CHECK_BUCKET=true
# R2 keeps versions, and rclone 1.60 (apt) then checks an upload with HEAD ?versionId=,
# which R2 answers 501: the upload counts as failed and the whole command runs again
export RCLONE_CONFIG_R2_NO_HEAD=true

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

DATA_DIR="${DATA_DIR:-/var/lib/fetih}"

for db in account game; do
  if [[ -f "$DATA_DIR/${db}.db" ]]; then
    sqlite3 "$DATA_DIR/${db}.db" ".backup '$TMP/${db}.db'"
  fi
done
tar -czf "$TMP/db.tar.gz" -C "$TMP" --ignore-failed-read account.db game.db 2>/dev/null || true
rm -f "$TMP/account.db" "$TMP/game.db"
if [[ "${1:-}" == daily ]]; then
  rclone --config /dev/null copy "$TMP/" "r2:${R2_BUCKET}/backups/daily/$(date +%Y-%m-%d)/"
else
  rclone --config /dev/null copy "$TMP/" "r2:${R2_BUCKET}/backups/hourly/$(date +%Y-%m-%d-%H%M)/"
fi
