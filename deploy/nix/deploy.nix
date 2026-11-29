{ pkgs, lib, ... }:
let
  # The only thing the CI key may run. ssh passes the commit as the command; the host
  # builds that commit of main and switches to it. A failed switch keeps the old system.
  deploy = pkgs.writeShellScript "fetih-deploy" ''
    set -euo pipefail
    export PATH=/run/current-system/sw/bin:$PATH
    rev="''${SSH_ORIGINAL_COMMAND:-}"
    if [[ ! "$rev" =~ ^[0-9a-f]{40}$ ]]; then
      echo "usage: ssh root@host <40-hex commit>" >&2
      exit 2
    fi
    exec flock /run/fetih-deploy.lock \
      nixos-rebuild switch --flake "github:erkenms/fetih/$rev#fetih"
  '';
in
{
  users.users.root.openssh.authorizedKeys.keys = lib.optional (builtins.pathExists ./ci.pub)
    ''command="${deploy}",restrict ${lib.fileContents ./ci.pub}'';
}
