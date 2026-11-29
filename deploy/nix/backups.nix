{ pkgs, ... }:
let
  r2 = import ./r2.nix;
  # $1: hourly or daily. Daily adds the audit logs.
  backup = pkgs.writeShellScript "fetih-backup" ''
    set -euo pipefail
    source "$CREDENTIALS_DIRECTORY/r2"
    ${r2.rcloneEnv}
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT

    ${pkgs.mariadb}/bin/mariadb-dump --single-transaction --databases fetih_account fetih_game \
      | ${pkgs.gzip}/bin/gzip -c > "$tmp/db.sql.gz"
    if [ "$1" = daily ]; then
      dest="backups/daily/$(date +%Y-%m-%d)/"
      find /var/log/fetih -name '*-audit-*.jsonl' -printf '%P\n' \
        | ${pkgs.gnutar}/bin/tar -C /var/log/fetih -cf - -T - | ${pkgs.zstd}/bin/zstd -q -o "$tmp/audit.tar.zst"
    else
      dest="backups/hourly/$(date +%Y-%m-%d-%H%M)/"
    fi
    ${pkgs.rclone}/bin/rclone copy "$tmp/" "r2:$R2_BUCKET/$dest"
  '';
  unit = kind: {
    description = "${kind} backup to R2";
    after = [ "mysql.service" ];
    requires = [ "mysql.service" ];
    unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/r2.env";
    serviceConfig = {
      Type = "oneshot";
      User = "fetih";
      Group = "fetih";
      LoadCredential = "r2:/var/lib/fetih/secrets/r2.env";
      PrivateTmp = true;
      ExecStart = "${backup} ${kind}";
    };
  };
in
{
  systemd.services.fetih-backup-hourly = unit "hourly";
  systemd.services.fetih-backup-daily = unit "daily";

  systemd.timers.fetih-backup-hourly = {
    wantedBy = [ "timers.target" ];
    timerConfig = {
      OnCalendar = "hourly";
      Persistent = true;
      RandomizedDelaySec = "2m";
    };
  };
  systemd.timers.fetih-backup-daily = {
    wantedBy = [ "timers.target" ];
    timerConfig = {
      OnCalendar = "*-*-* 04:00:00";
      Persistent = true;
    };
  };
}
