#!/usr/bin/env bash
set -euo pipefail

# The client sources the build needs and git can't hold (the repo is public): the 5619 client
# (.local/client/co_5619) and the old Turkish client's art (fo_3105), one .tar.zst of each
# folder's contents in the private R2 bucket fetih, client-base/. Two streams of 670 MB beat
# 78,000 small files. push uploads them from this Mac; pull fetches the ones missing here
# (GitHub, cloud agents, a new machine). Beside them, fonts/ has the Mac's Times New Roman, which
# the channel buttons are drawn in (tools/build/ChannelButtons.cs); pull installs it on Linux.
# Reads deploy/.env (R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY, with access to the bucket).
# Usage: ./deploy/sources.sh push|pull

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
[[ -f "${ROOT}/deploy/.env" ]] && set -a && source "${ROOT}/deploy/.env" && set +a
: "${R2_ACCESS_KEY_ID:?Set R2_ACCESS_KEY_ID}" "${R2_SECRET_ACCESS_KEY:?Set R2_SECRET_ACCESS_KEY}"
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
BUCKET="r2:${R2_SOURCES:-fetih/client-base}"
CLIENT="${ROOT}/.local/client"
NAMES=(co_5619 fo_3105)

case "${1:-}" in
  push)
    for n in "${NAMES[@]}"; do
      echo "Packing and uploading ${n}..."
      tar -C "${CLIENT}/${n}" --exclude .DS_Store -cf - . | zstd -T0 -10 -q |
        rclone --config /dev/null rcat "${BUCKET}/${n}.tar.zst"
    done
    rclone --config /dev/null copy /System/Library/Fonts/Supplemental/ "${BUCKET}/fonts/" \
      --include "Times New Roman*.ttf"
    ;;
  pull)
    mkdir -p "$CLIENT"
    for n in "${NAMES[@]}"; do
      if [[ -d "${CLIENT}/${n}" ]]; then echo "${n}: already here"; continue; fi
      echo "Downloading ${n}..."
      mkdir -p "${CLIENT}/${n}.part"
      rclone --config /dev/null cat "${BUCKET}/${n}.tar.zst" | zstd -d -q | tar -C "${CLIENT}/${n}.part" -xf -
      mv "${CLIENT}/${n}.part" "${CLIENT}/${n}"
    done
    if [[ "$(uname)" == Linux ]] && ! fc-list | grep -q "Times New Roman"; then
      rclone --config /dev/null copy "${BUCKET}/fonts/" "${HOME}/.local/share/fonts/"
      fc-cache -f > /dev/null
    fi
    ;;
  *) echo "Usage: ./deploy/sources.sh push|pull"; exit 2 ;;
esac
