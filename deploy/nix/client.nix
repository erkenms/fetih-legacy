{ pkgs, lib, self, ... }:
let
  pins = import ./client-base.nix;
  r2 = import ./r2.nix;
  fs = lib.fileset;
  # What the client, web assets and patches are built from. The build runs again only when
  # one of these changes (the unit's script names this store path).
  inputs = fs.toSource {
    root = ../..;
    fileset = fs.unions [
      ../../client
      ../../tools
      ../../src/Fetih.Launcher
      ../../src/Fetih.Patch
      ../../src/Fetih.Game/Data
      ../../src/Fetih.Web/Features/Maps/MapTileRenderer.cs
      ./client-base.nix
      ./r2.nix
    ];
  };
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

  # Run by fetih-client after a build; run it by hand to upload what is on disk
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
      rclone() { ${pkgs.rclone}/bin/rclone --config /dev/null "$@"; }
      immutable="Cache-Control: public, max-age=31536000, immutable"

      # Objects and versioned manifests first (sync also drops what the publisher collected),
      # then the latest manifest that points at them
      rclone sync "$patch/objects" "$dest/objects" --ignore-existing --fast-list --transfers 64 --checkers 64 --header-upload "$immutable"
      rclone sync "$patch/manifests" "$dest/manifests" --ignore-existing --fast-list --transfers 64 --checkers 64 --header-upload "$immutable"
      rclone copyto "$patch/manifest.json" "$dest/manifest.json" --header-upload "Cache-Control: no-cache"
      if [ -f "$patch/download/Fetih.exe" ]; then
        rclone copyto "$patch/download/Fetih.exe" "$dest/Fetih.exe" --header-upload "Cache-Control: no-cache"
      fi
    '';
  };

  # The full source the build runs in, outside the unit so other commits leave it alone
  environment.etc."fetih/source".source = "${self}";

  systemd.services.fetih-client = {
    description = "Build the client, web assets and patches, then upload the patches";
    wants = [ "network-online.target" "fetih-client-base.service" ];
    after = [ "network-online.target" "fetih-client-base.service" ];
    requires = [ "fetih-client-base.service" ];
    wantedBy = [ "multi-user.target" ];
    unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/r2.env";
    path = [ pkgs.dotnetCorePackages.sdk_11_0 ];
    environment = {
      HOME = "/var/cache/fetih-client";
      DOTNET_CLI_TELEMETRY_OPTOUT = "1";
      DOTNET_NOLOGO = "1";
      LD_LIBRARY_PATH = lib.makeLibraryPath [ pkgs.stdenv.cc.cc.lib pkgs.zlib pkgs.fontconfig pkgs.freetype ];
    };
    serviceConfig = {
      Type = "oneshot";
      RemainAfterExit = true;
      CacheDirectory = "fetih-client";
      PrivateTmp = true;
    };
    script = ''
      # Inputs: ${inputs}
      src="$(mktemp -d)"
      cp -r /etc/fetih/source/. "$src"
      chmod -R u+w "$src"
      cd "$src"
      dotnet run tools/build.cs all \
        --base /var/lib/fetih/client/base/co_5619 \
        --art /var/lib/fetih/client/base/fo_3105 \
        --out /var/lib/fetih/client/built \
        --assets /var/lib/fetih/client/assets \
        --patch /var/lib/fetih/client/patch \
        --ip 163.5.53.47 \
        --url https://fetihoyun.com \
        --patch-url ${r2.indirUrl}
      chmod -R a+rX /var/lib/fetih/client/built /var/lib/fetih/client/assets /var/lib/fetih/client/patch
      systemctl start fetih-indir.service
    '';
  };
}
