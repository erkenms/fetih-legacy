#!/usr/bin/env bash
set -euo pipefail

# Builds client, web assets, and launcher patches locally, uploads patches to R2,
# and syncs client maps + web assets to the VPS.
# Reads deploy/.env if present (DEPLOY_HOST, DEPLOY_USER, R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY).
# Usage: ./deploy/publish-client.sh [server-ip] [user@host]

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[[ -f "${ROOT}/deploy/.env" ]] && set -a && source "${ROOT}/deploy/.env" && set +a

SERVER_IP="${1:-${DEPLOY_HOST:-}}"
: "${SERVER_IP:?Set DEPLOY_HOST in deploy/.env or pass server-ip}"
TARGET="${2:-${DEPLOY_HOST:+${DEPLOY_USER:-root}@${DEPLOY_HOST}}}"
R2_ENDPOINT="${R2_ENDPOINT:-https://c5d0a890b5bb2397e192cef5873bdd90.r2.cloudflarestorage.com}"
R2_INDIR_BUCKET="${R2_INDIR_BUCKET:-fetih-indir}"

cd "$ROOT"
dotnet run tools/build/build.cs all \
  --base "${ROOT}/.local/client/co_5619" \
  --art "${ROOT}/.local/client/fo_3105" \
  --ip "$SERVER_IP" \
  --url https://fetihoyun.com \
  --patch-url https://indir.fetihoyun.com

if [[ -n "$TARGET" ]]; then
  echo "Syncing map/ini files and web assets to ${TARGET}..."
  rsync -az --delete "${ROOT}/.local/client/fetih/ini/" "${TARGET}:/opt/fetih/client/ini/"
  rsync -az --delete "${ROOT}/.local/client/fetih/map/" "${TARGET}:/opt/fetih/client/map/"
  rsync -az --delete "${ROOT}/.local/assets/" "${TARGET}:/opt/fetih/assets/"
  ssh "$TARGET" "chown -R fetih:fetih /opt/fetih/client /opt/fetih/assets"
fi

if [[ -z "${R2_ACCESS_KEY_ID:-}" || -z "${R2_SECRET_ACCESS_KEY:-}" ]]; then
  echo "Skipping R2 upload (set R2_ACCESS_KEY_ID and R2_SECRET_ACCESS_KEY to upload to ${R2_INDIR_BUCKET})."
  exit 0
fi

export RCLONE_CONFIG_R2_TYPE=s3
export RCLONE_CONFIG_R2_PROVIDER=Cloudflare
export RCLONE_CONFIG_R2_ACCESS_KEY_ID="$R2_ACCESS_KEY_ID"
export RCLONE_CONFIG_R2_SECRET_ACCESS_KEY="$R2_SECRET_ACCESS_KEY"
export RCLONE_CONFIG_R2_ENDPOINT="$R2_ENDPOINT"
export RCLONE_CONFIG_R2_REGION=auto
export RCLONE_CONFIG_R2_NO_CHECK_BUCKET=true

PATCH="${ROOT}/.local/client/patch"
IMMUTABLE="Cache-Control: public, max-age=31536000, immutable"

rclone --config /dev/null sync "$PATCH/objects" "r2:${R2_INDIR_BUCKET}/objects" --ignore-existing --fast-list --transfers 64 --checkers 64 --header-upload "$IMMUTABLE"
rclone --config /dev/null sync "$PATCH/manifests" "r2:${R2_INDIR_BUCKET}/manifests" --ignore-existing --fast-list --transfers 64 --checkers 64 --header-upload "$IMMUTABLE"
rclone --config /dev/null copyto "$PATCH/manifest.json" "r2:${R2_INDIR_BUCKET}/manifest.json" --header-upload "Cache-Control: no-cache"
if [[ -f "$PATCH/download/Fetih.exe" ]]; then
  rclone --config /dev/null copyto "$PATCH/download/Fetih.exe" "r2:${R2_INDIR_BUCKET}/Fetih.exe" --header-upload "Cache-Control: no-cache"
fi
echo "Client published."
