{ pkgs, ... }:
{
  # Every Fetih service runs as the fetih user and signs in over the socket as it
  services.mysql = {
    enable = true;
    package = pkgs.mariadb;
    ensureDatabases = [ "fetih_account" "fetih_game" ];
    ensureUsers = [
      {
        name = "fetih";
        ensurePermissions = {
          "fetih_account.*" = "ALL PRIVILEGES";
          "fetih_game.*" = "ALL PRIVILEGES";
        };
      }
    ];
    settings.mysqld = {
      skip-networking = true;
      character-set-server = "utf8mb3";
      collation-server = "utf8mb3_bin";
    };
  };
}
