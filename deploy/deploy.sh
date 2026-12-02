#!/usr/bin/env bash
set -euo pipefail

# Builds and ships everything to the Ubuntu server over SSH, in the order that keeps the running
# servers whole: the client's ini and maps, the web assets, the launcher's patches (R2), then the
# binaries and data, then the restart. Each build step is incremental, so an unchanged client
# or asset costs seconds.
# Without the client sources (.local/client/co_5619, as on CI) or with --code it ships only the
# binaries and data.
# Account and web restart now; game picks up its binary at 04:00 (fetih-daily: stop, back up,
# start) unless --now. The systemd units come from deploy/systemd/.
# Reads deploy/.env (DEPLOY_HOST, DEPLOY_USER, R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY).
# Usage: ./deploy/deploy.sh [--now] [--code] [--maps all|ids] [user@host]

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[[ -f "${ROOT}/deploy/.env" ]] && set -a && source "${ROOT}/deploy/.env" && set +a

RESTART_GAME=false
CODE_ONLY=false
MAPS=()
TARGET=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --now) RESTART_GAME=true ;;
    --code) CODE_ONLY=true ;;
    --maps) MAPS=(--maps "$2"); shift ;;
    *) TARGET="$1" ;;
  esac
  shift
done
TARGET="${TARGET:-${DEPLOY_HOST:+${DEPLOY_USER:-root}@${DEPLOY_HOST}}}"
: "${TARGET:?Set DEPLOY_HOST in deploy/.env or pass user@host}"
SERVER_IP="${DEPLOY_HOST:-${TARGET#*@}}"
if [[ "$CODE_ONLY" == "false" && ! -d "${ROOT}/.local/client/co_5619" ]]; then
  echo "No client sources in .local/client/co_5619: shipping code only."
  CODE_ONLY=true
fi

OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT
VERSION="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo unknown)"
cd "$ROOT"

# 1. Build
if [[ "$CODE_ONLY" == "false" ]]; then
  echo "Building client, web assets, and patches..."
  dotnet run tools/build/build.cs all \
    --base "${ROOT}/.local/client/co_5619" \
    --art "${ROOT}/.local/client/fo_3105" \
    --ip "$SERVER_IP" \
    --url https://fetihoyun.com \
    --patch-url https://indir.fetihoyun.com \
    ${MAPS[@]+"${MAPS[@]}"}
fi

publish() {
  echo "Publishing $1 (${VERSION})..."
  dotnet publish "${ROOT}/src/$1/$1.csproj" \
    -c Release -r linux-x64 --self-contained -p:SourceRevisionId="${VERSION}" -o "${OUT}/$2" --nologo -v minimal
}
publish Fetih.Account account
publish Fetih.Game game
publish Fetih.Web web

# The repo configs point at the dev checkout's .local; ship server paths instead
server_paths() {
  local file="${OUT}/$1"
  jq "$2" "$file" > "${file}.tmp" && mv "${file}.tmp" "$file"
}
DB=/var/lib/fetih
server_paths account/Fetih.Account.config "
  .Database.Path = \"${DB}/account.db\" |
  .Logging.DatabasePath = \"${DB}/logs.db\""
server_paths game/Fetih.Game.config "
  .Database.Path = \"${DB}/game.db\" |
  .AccountDatabase.Path = \"${DB}/account.db\" |
  .Maps.ClientDirectory = \"/opt/fetih/client\" |
  .Data.Directory = \"/opt/fetih/data\" |
  .Logging.DatabasePath = \"${DB}/logs.db\""
server_paths web/Fetih.Web.config "
  .Database.Path = \"${DB}/game.db\" |
  .AccountDatabase.Path = \"${DB}/account.db\" |
  .Paths.DataDirectory = \"/opt/fetih/data\" |
  .Paths.AssetsDirectory = \"/opt/fetih/assets\" |
  .Paths.ClientDirectory = \"/opt/fetih/client\" |
  .Paths.KeysDirectory = \"${DB}/web-keys\" |
  .Logging.DatabasePath = \"${DB}/logs.db\""

# 2. What the binaries read, before the binaries
if [[ "$CODE_ONLY" == "false" ]]; then
  echo "Uploading client ini/maps and web assets to ${TARGET}..."
  rsync -az --delete "${ROOT}/.local/client/fetih/ini/" "${TARGET}:/opt/fetih/client/ini/"
  rsync -az --delete "${ROOT}/.local/client/fetih/map/" "${TARGET}:/opt/fetih/client/map/"
  # Map tiles are rendered only with --maps: a build without them mustn't take the server's away
  rsync -az --delete --filter 'P /maps/*/' "${ROOT}/.local/assets/" "${TARGET}:/opt/fetih/assets/"

  if [[ -n "${R2_ACCESS_KEY_ID:-}" && -n "${R2_SECRET_ACCESS_KEY:-}" ]]; then
    echo "Uploading patches to R2..."
    export RCLONE_CONFIG_R2_TYPE=s3
    export RCLONE_CONFIG_R2_PROVIDER=Cloudflare
    export RCLONE_CONFIG_R2_ACCESS_KEY_ID="$R2_ACCESS_KEY_ID"
    export RCLONE_CONFIG_R2_SECRET_ACCESS_KEY="$R2_SECRET_ACCESS_KEY"
    export RCLONE_CONFIG_R2_ENDPOINT="${R2_ENDPOINT:-https://c5d0a890b5bb2397e192cef5873bdd90.r2.cloudflarestorage.com}"
    export RCLONE_CONFIG_R2_REGION=auto
    export RCLONE_CONFIG_R2_NO_CHECK_BUCKET=true
    # R2 keeps versions, and rclone 1.60 (apt) then checks an upload with HEAD ?versionId=,
    # which R2 answers 501: the upload counts as failed and the whole command runs again
    export RCLONE_CONFIG_R2_NO_HEAD=true
    BUCKET="${R2_INDIR_BUCKET:-fetih-indir}"
    PATCH="${ROOT}/.local/client/patch"
    IMMUTABLE="Cache-Control: public, max-age=31536000, immutable"
    for dir in objects manifests; do
      rclone --config /dev/null sync "$PATCH/$dir" "r2:${BUCKET}/$dir" --ignore-existing --fast-list \
        --transfers 64 --checkers 64 --header-upload "$IMMUTABLE"
    done
    rclone --config /dev/null copyto "$PATCH/manifest.json" "r2:${BUCKET}/manifest.json" --header-upload "Cache-Control: no-cache"
    if [[ -f "$PATCH/download/Fetih.exe" ]]; then
      rclone --config /dev/null copyto "$PATCH/download/Fetih.exe" "r2:${BUCKET}/Fetih.exe" --header-upload "Cache-Control: no-cache"
    fi
  else
    echo "Skipping R2 (set R2_ACCESS_KEY_ID and R2_SECRET_ACCESS_KEY in deploy/.env to upload patches)."
  fi
fi

# 3. Binaries, data, restart
echo "Uploading binaries and game data to ${TARGET}..."
rsync -az --delete "${OUT}/account/" "${TARGET}:/opt/fetih/account/"
rsync -az --delete "${OUT}/game/" "${TARGET}:/opt/fetih/game/"
rsync -az --delete "${OUT}/web/" "${TARGET}:/opt/fetih/web/"
rsync -az --delete "${ROOT}/data/" "${TARGET}:/opt/fetih/data/"
rsync -az "${ROOT}/deploy/backup.sh" "${TARGET}:/opt/fetih/backup.sh"
rsync -a "${ROOT}"/deploy/systemd/fetih-* "${TARGET}:/etc/systemd/system/"
ssh "$TARGET" "chown root:root /etc/systemd/system/fetih-*; \
  systemctl disable --now fetih-game-restart.timer 2>/dev/null; \
  rm -f /etc/systemd/system/fetih-game-restart.*; systemctl daemon-reload && \
  systemctl enable --quiet fetih-account fetih-game fetih-web fetih-backup.timer fetih-daily.timer && \
  systemctl start fetih-backup.timer fetih-daily.timer"

# The backup's R2 key, so fetih-backup.timer never runs without one
if [[ -n "${R2_ACCESS_KEY_ID:-}" && -n "${R2_SECRET_ACCESS_KEY:-}" ]]; then
  printf 'R2_ACCESS_KEY_ID=%s\nR2_SECRET_ACCESS_KEY=%s\n' "$R2_ACCESS_KEY_ID" "$R2_SECRET_ACCESS_KEY" |
    ssh "$TARGET" 'umask 027 && cat > /etc/fetih/r2.env && chown root:fetih /etc/fetih/r2.env'
fi

SERVICES="fetih-account fetih-web"
if [[ "$RESTART_GAME" == "true" ]]; then
  SERVICES="$SERVICES fetih-game"
  echo "Restarting account, web, and game..."
else
  echo "Restarting account and web (game staged for 04:00; --now restarts it too)..."
fi
ssh "$TARGET" "chown -R fetih:fetih /opt/fetih && chmod +x /opt/fetih/backup.sh && systemctl restart $SERVICES"
echo "Deploy complete (${VERSION})."
