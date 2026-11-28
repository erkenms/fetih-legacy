{ pkgs, ... }:
let
  pins = import ./client-base.nix;
  r2 = import ./r2.nix;
  repoUrl = "https://github.com/erkenms/fetih.git";

  webhookScript = pkgs.writeText "fetih-deploy-webhook.py" ''
    import hashlib
    import hmac
    import http.server
    import json
    import os
    import sys
    import threading
    import time

    CRED_PATH = os.path.join(os.environ["CREDENTIALS_DIRECTORY"], "webhook-secret")
    TRIGGER = "/var/lib/fetih/deploy/trigger"
    MAX_BODY = 1024 * 1024

    with open(CRED_PATH, "rb") as f:
        SECRET = f.read().strip()
    if not SECRET:
        sys.exit("webhook secret is empty")


    class Handler(http.server.BaseHTTPRequestHandler):
        def do_POST(self):
            try:
                length = int(self.headers.get("Content-Length", "-1"))
            except ValueError:
                self.send_error(400)
                return
            if length < 0 or length > MAX_BODY:
                self.send_error(413 if length > MAX_BODY else 400)
                return

            body = self.rfile.read(length)
            sig = self.headers.get("X-Hub-Signature-256", "")
            expected = "sha256=" + hmac.new(SECRET, body, hashlib.sha256).hexdigest()
            if not hmac.compare_digest(sig, expected):
                self.send_error(403)
                return

            event = self.headers.get("X-GitHub-Event", "")
            if event == "ping":
                self._reply(200, b"pong\n")
                return
            if event != "push":
                self._reply(200, b"ignored\n")
                return

            try:
                payload = json.loads(body)
            except json.JSONDecodeError:
                self.send_error(400)
                return

            ref = payload.get("ref", "")
            if ref == "refs/heads/main" or ref.startswith("refs/tags/v"):
                tmp = f"{TRIGGER}.tmp.{os.getpid()}.{threading.get_ident()}"
                with open(tmp, "w", encoding="utf-8") as f:
                    f.write(f"{int(time.time())} {ref}\n")
                os.replace(tmp, TRIGGER)
                print(f"queued deploy for {ref}", file=sys.stderr, flush=True)
                self._reply(202, b"queued\n")
                return

            self._reply(200, b"ignored\n")

        def _reply(self, code, data):
            self.send_response(code)
            self.send_header("Content-Type", "text/plain")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def log_message(self, fmt, *args):
            pass


    if __name__ == "__main__":
        http.server.ThreadingHTTPServer(("127.0.0.1", 9830), Handler).serve_forever()
  '';
in
{
  systemd.services.fetih-client-base = {
    description = "Fetch and verify pinned client base archives from R2";
    wants = [ "network-online.target" ];
    after = [ "network-online.target" ];
    unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/r2.env";
    serviceConfig = {
      Type = "oneshot";
      LoadCredential = "r2:/var/lib/fetih/secrets/r2.env";
      PrivateTmp = true;
    };
    script = ''
      set -euo pipefail
      source /run/credentials/fetih-client-base.service/r2
      ${r2.rcloneEnv}

      fetch_one() {
        local name="$1"
        local expected="$2"
        local dest="/var/lib/fetih/client/base/$name"
        local stamp="$dest/.sha256"
        if [ -f "$stamp" ] && [ "$(cat "$stamp")" = "$expected" ]; then
          return 0
        fi
        local tmp="$(mktemp -d)"
        ${pkgs.rclone}/bin/rclone copyto "r2:$R2_BUCKET/client-base/$name.tar.zst" "$tmp/$name.tar.zst"
        echo "$expected  $tmp/$name.tar.zst" | ${pkgs.coreutils}/bin/sha256sum -c -
        rm -rf "$dest.new"
        mkdir -p "$dest.new"
        ${pkgs.zstd}/bin/zstd -dc "$tmp/$name.tar.zst" | ${pkgs.gnutar}/bin/tar -C "$dest.new" -xf -
        chmod -R a+rX "$dest.new"
        echo "$expected" > "$dest.new/.sha256"
        rm -rf "$dest.old"
        [ -d "$dest" ] && mv "$dest" "$dest.old" || true
        mv "$dest.new" "$dest"
        rm -rf "$dest.old" "$tmp"
      }

      fetch_one "co_5619" "${pins.co_5619}"
      fetch_one "fo_3105" "${pins.fo_3105}"
    '';
  };

  # Run by fetih-deploy after a client build; run it by hand to upload what is on disk.
  # Fails without r2.env, so a tag without its patches never reaches prod.
  systemd.services.fetih-indir = {
    description = "Upload the patch files and Fetih.exe to ${r2.indirUrl}";
    wants = [ "network-online.target" ];
    after = [ "network-online.target" ];
    serviceConfig = {
      Type = "oneshot";
      LoadCredential = "r2:/var/lib/fetih/secrets/r2.env";
    };
    script = ''
      set -euo pipefail
      source /run/credentials/fetih-indir.service/r2
      ${r2.rcloneEnv}
      patch=/var/lib/fetih/client/patch
      dest="r2:${r2.indirBucket}"
      rclone() { ${pkgs.rclone}/bin/rclone "$@"; }
      immutable="Cache-Control: public, max-age=31536000, immutable"

      # Objects and versioned manifests first (sync also drops what the publisher collected),
      # then the latest manifest that points at them
      rclone sync "$patch/objects" "$dest/objects" --ignore-existing --header-upload "$immutable"
      rclone sync "$patch/manifests" "$dest/manifests" --ignore-existing --header-upload "$immutable"
      rclone copyto "$patch/manifest.json" "$dest/manifest.json" --header-upload "Cache-Control: no-cache"
      if [ -f "$patch/download/Fetih.exe" ]; then
        rclone copyto "$patch/download/Fetih.exe" "$dest/Fetih.exe" --header-upload "Cache-Control: no-cache"
      fi
    '';
  };

  systemd.services.fetih-deploy = {
    description = "Self-deploy main (NixOS + test) and latest v* tag (prod + client)";
    wants = [ "network-online.target" "fetih-client-base.service" ];
    after = [ "network-online.target" "fetih-client-base.service" "mysql.service" ];
    path = with pkgs; [
      git
      nix
      nixos-rebuild
      systemd
      dotnetCorePackages.sdk_11_0
      coreutils
      gnugrep
      gawk
    ];
    serviceConfig = {
      Type = "oneshot";
      Environment = [
        "DOTNET_CLI_TELEMETRY_OPTOUT=1"
        "LD_LIBRARY_PATH=${pkgs.lib.makeLibraryPath [ pkgs.stdenv.cc.cc.lib pkgs.zlib pkgs.fontconfig pkgs.freetype ]}"
      ];
    };
    script = ''
      set -euo pipefail
      export PATH="/run/current-system/sw/bin:$PATH"

      REPOS="/var/lib/fetih/repos"
      DEPLOY="/var/lib/fetih/deploy"
      STUDIO="/var/lib/fetih/studio"
      STATE="$DEPLOY/state"
      TRIGGER="$DEPLOY/trigger"
      mkdir -p "$REPOS" "$DEPLOY" "$STATE"

      # Drain triggers that arrive while a deploy is already running.
      while true; do
        rm -f "$TRIGGER"

        # 1. Fetch main + tags
        if [ ! -d "$REPOS/main/.git" ]; then
          git clone --branch main "${repoUrl}" "$REPOS/main"
        else
          git -C "$REPOS/main" fetch --prune --tags --force origin main
        fi

        MAIN_REV="$(git -C "$REPOS/main" rev-parse origin/main)"
        PREV_MAIN="$(cat "$STATE/main.rev" 2>/dev/null || true)"

        if [ "$MAIN_REV" != "$PREV_MAIN" ]; then
          git -C "$REPOS/main" checkout -f "$MAIN_REV"

          # Apply NixOS configuration from main; failed switch leaves previous generation running
          nixos-rebuild switch --flake "$REPOS/main#fetih" --no-write-lock-file

          # Reset Studio writable checkout to origin/main
          if [ ! -d "$STUDIO/.git" ]; then
            git clone --branch main "${repoUrl}" "$STUDIO"
          else
            git -C "$STUDIO" fetch --prune origin main
          fi
          git -C "$STUDIO" reset --hard "$MAIN_REV"
          git -C "$STUDIO" clean -fd src/Fetih.Game/Data
          chown -R fetih-test-web:fetih-test "$STUDIO"
          chmod -R g+rX "$STUDIO"

          # Build test services from main
          nix build "$REPOS/main#fetih-game" --out-link "$DEPLOY/test-game.new" --no-write-lock-file
          nix build "$REPOS/main#fetih-web" --out-link "$DEPLOY/test-web.new" --no-write-lock-file
          mv -Tf "$DEPLOY/test-game.new" "$DEPLOY/test-game"
          mv -Tf "$DEPLOY/test-web.new" "$DEPLOY/test-web"

          systemctl restart fetih-test-game fetih-test-web
          systemctl restart fetih-db-grants.service || true
          echo "$MAIN_REV" > "$STATE/main.rev"
        fi

        # 2. Check latest v* tag for production + client
        LATEST_TAG="$(git -C "$REPOS/main" tag -l 'v*' --sort=-v:refname | head -n1 || true)"
        PREV_TAG="$(cat "$STATE/prod.tag" 2>/dev/null || true)"

        if [ -n "$LATEST_TAG" ] && [ "$LATEST_TAG" != "$PREV_TAG" ]; then
          if [ ! -d "$REPOS/prod/.git" ]; then
            git clone --tags "${repoUrl}" "$REPOS/prod"
          else
            git -C "$REPOS/prod" fetch --prune --tags --force origin
          fi
          git -C "$REPOS/prod" checkout -f "tags/$LATEST_TAG"

          nix build "$REPOS/prod#fetih-account" --out-link "$DEPLOY/prod-account.new" --no-write-lock-file
          nix build "$REPOS/prod#fetih-game" --out-link "$DEPLOY/prod-game.new" --no-write-lock-file
          nix build "$REPOS/prod#fetih-web" --out-link "$DEPLOY/prod-web.new" --no-write-lock-file

          # Build client, low-zoom assets, and patches when base archives are present
          if [ -d /var/lib/fetih/client/base/co_5619 ] && [ -d /var/lib/fetih/client/base/fo_3105 ]; then
            (cd "$REPOS/prod" && dotnet run tools/build.cs all \
              --base /var/lib/fetih/client/base/co_5619 \
              --art /var/lib/fetih/client/base/fo_3105 \
              --out /var/lib/fetih/client/built \
              --assets /var/lib/fetih/client/assets \
              --patch /var/lib/fetih/client/patch \
              --ip 163.5.53.47 \
              --url https://fetihoyun.com \
              --patch-url ${r2.indirUrl})
            chmod -R a+rX /var/lib/fetih/client/built /var/lib/fetih/client/assets /var/lib/fetih/client/patch
            systemctl start fetih-indir.service
          fi

          # Graceful countdown on production game server before switching
          if systemctl is-active --quiet fetih-prod-game.service && [ -x "$DEPLOY/prod-web/bin/Fetih.Web" ]; then
            if "$DEPLOY/prod-web/bin/Fetih.Web" shutdown-game 127.0.0.1 5817 60 "Sunucu güncelleniyor ($LATEST_TAG)"; then
              for _ in $(seq 1 95); do
                systemctl is-active --quiet fetih-prod-game.service || break
                sleep 1
              done
            fi
          fi

          mv -Tf "$DEPLOY/prod-account.new" "$DEPLOY/prod-account"
          mv -Tf "$DEPLOY/prod-game.new" "$DEPLOY/prod-game"
          mv -Tf "$DEPLOY/prod-web.new" "$DEPLOY/prod-web"

          systemctl restart fetih-account fetih-prod-game fetih-prod-web
          systemctl restart fetih-db-grants.service || true
          echo "$LATEST_TAG" > "$STATE/prod.tag"
        fi

        [ -f "$TRIGGER" ] || break
      done
    '';
  };

  systemd.services.fetih-deploy-webhook = {
    description = "GitHub push webhook listener for fetih-deploy";
    after = [ "network.target" ];
    wantedBy = [ "multi-user.target" ];
    unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/github-webhook";
    serviceConfig = {
      User = "fetih-deploy";
      Group = "fetih-deploy";
      ExecStart = "${pkgs.python3}/bin/python3 ${webhookScript}";
      LoadCredential = "webhook-secret:/var/lib/fetih/secrets/github-webhook";
      ReadWritePaths = [ "/var/lib/fetih/deploy" ];
      NoNewPrivileges = true;
      ProtectSystem = "strict";
      ProtectHome = true;
      PrivateTmp = true;
      PrivateDevices = true;
      ProtectKernelTunables = true;
      ProtectKernelModules = true;
      ProtectControlGroups = true;
      RestrictSUIDSGID = true;
      LockPersonality = true;
      RestrictNamespaces = true;
      CapabilityBoundingSet = "";
      AmbientCapabilities = "";
      SystemCallArchitectures = "native";
      Restart = "always";
      RestartSec = "5s";
      MemoryMax = "64M";
    };
  };

  systemd.paths.fetih-deploy = {
    wantedBy = [ "multi-user.target" ];
    pathConfig = {
      PathExists = "/var/lib/fetih/deploy/trigger";
      Unit = "fetih-deploy.service";
    };
  };

  systemd.timers.fetih-deploy = {
    wantedBy = [ "timers.target" ];
    timerConfig = {
      OnBootSec = "30s";
      Unit = "fetih-deploy.service";
    };
  };
}
