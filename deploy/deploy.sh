#!/usr/bin/env bash
set -euo pipefail

# Publishes self-contained linux-x64 binaries and deploys them to an Ubuntu server over SSH.
# Reads deploy/.env if present (DEPLOY_HOST, DEPLOY_USER).
# Restarts account and web immediately; game picks up the new binary at the 04:00 daily
# restart unless --now is passed.
# Usage: ./deploy/deploy.sh [--now] [user@host]

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[[ -f "${ROOT}/deploy/.env" ]] && set -a && source "${ROOT}/deploy/.env" && set +a

RESTART_GAME=false
TARGET=""
for arg in "$@"; do
  if [[ "$arg" == "--now" ]]; then
    RESTART_GAME=true
  else
    TARGET="$arg"
  fi
done
TARGET="${TARGET:-${DEPLOY_HOST:+${DEPLOY_USER:-root}@${DEPLOY_HOST}}}"
: "${TARGET:?Set DEPLOY_HOST in deploy/.env or pass user@host}"
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT
VERSION="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo unknown)"

publish() {
  local project="$1"
  local dest="$2"
  echo "Publishing ${project} (${VERSION})..."
  dotnet publish "${ROOT}/src/${project}/${project}.csproj" \
    -c Release -r linux-x64 --self-contained -p:SourceRevisionId="${VERSION}" -o "${OUT}/${dest}" --nologo -v minimal
}

publish Fetih.Account account
publish Fetih.Game game
publish Fetih.Web web

echo "Uploading binaries, game data, and backup script to ${TARGET}..."
rsync -az --delete "${OUT}/account/" "${TARGET}:/opt/fetih/account/"
rsync -az --delete "${OUT}/game/" "${TARGET}:/opt/fetih/game/"
rsync -az --delete "${OUT}/web/" "${TARGET}:/opt/fetih/web/"
rsync -az --delete "${ROOT}/data/" "${TARGET}:/opt/fetih/data/"
rsync -az "${ROOT}/deploy/backup.sh" "${TARGET}:/opt/fetih/backup.sh"

if [[ "$RESTART_GAME" == "true" ]]; then
  echo "Restarting account, web, and game..."
  ssh "$TARGET" "chown -R fetih:fetih /opt/fetih && chmod +x /opt/fetih/backup.sh && systemctl restart fetih-account fetih-web fetih-game"
else
  echo "Restarting account and web (game staged for 04:00 restart; pass --now to restart immediately)..."
  ssh "$TARGET" "chown -R fetih:fetih /opt/fetih && chmod +x /opt/fetih/backup.sh && systemctl restart fetih-account fetih-web"
fi
echo "Deploy complete."
