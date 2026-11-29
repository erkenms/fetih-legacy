#!/usr/bin/env bash
set -euo pipefail

# Publishes self-contained linux-x64 binaries and deploys them to an Ubuntu server over SSH.
# Usage: ./deploy/deploy.sh root@<ip>

TARGET="${1:?Usage: deploy.sh <user@host>}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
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
