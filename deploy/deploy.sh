#!/usr/bin/env bash
set -euo pipefail

# Publishes self-contained linux-x64 binaries and deploys them to an Ubuntu server over SSH.
# Reads deploy/.env if present (DEPLOY_HOST, DEPLOY_USER).
# Usage: ./deploy/deploy.sh [user@host]

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[[ -f "${ROOT}/deploy/.env" ]] && set -a && source "${ROOT}/deploy/.env" && set +a

TARGET="${1:-${DEPLOY_HOST:+${DEPLOY_USER:-root}@${DEPLOY_HOST}}}"
: "${TARGET:?Set DEPLOY_HOST in deploy/.env or pass user@host}"
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT

publish() {
  local project="$1"
  local dest="$2"
  echo "Publishing ${project}..."
  dotnet publish "${ROOT}/src/${project}/${project}.csproj" \
    -c Release -r linux-x64 --self-contained -o "${OUT}/${dest}" --nologo -v minimal
}

publish Fetih.Account account
publish Fetih.Game game
publish Fetih.Web web

echo "Uploading binaries, game data, and backup script to ${TARGET}..."
rsync -az --delete "${OUT}/account/" "${TARGET}:/opt/fetih/account/"
rsync -az --delete "${OUT}/game/" "${TARGET}:/opt/fetih/game/"
rsync -az --delete "${OUT}/web/" "${TARGET}:/opt/fetih/web/"
rsync -az --delete "${ROOT}/src/Fetih.Game/Data/" "${TARGET}:/opt/fetih/data/"
rsync -az "${ROOT}/deploy/backup.sh" "${TARGET}:/opt/fetih/backup.sh"

echo "Restarting services..."
ssh "$TARGET" "chown -R fetih:fetih /opt/fetih && chmod +x /opt/fetih/backup.sh && systemctl restart fetih-account fetih-web fetih-game"
echo "Deploy complete."
