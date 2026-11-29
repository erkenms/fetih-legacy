{ pkgs, lib, self, ... }:
let
  packages = self.packages.x86_64-linux;
  socket = "/run/mysqld/mysqld.sock";
  gameSource = ../../src/Fetih.Game;
  client = "/var/lib/fetih/client";
  hardened = {
    User = "fetih";
    Group = "fetih";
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
  };
  db = prefix: schema: {
    "${prefix}Hostname" = socket;
    "${prefix}Schema" = schema;
    "${prefix}Username" = "fetih";
    "${prefix}Password" = "";
  };
  logging = prefix: dir: {
    "${prefix}Logging__Directory" = "/var/log/fetih/${dir}";
    "${prefix}Logging__Level" = "info";
    "${prefix}Logging__ConsoleLevel" = "warn";
    "${prefix}Logging__RetainDays" = "90";
  };

  # Players get a countdown; ExecStop then waits for the game to exit on its own
  stopGame = pkgs.writeShellScript "fetih-game-stop" ''
    ${packages.fetih-web}/bin/Fetih.Web shutdown-game 127.0.0.1 5817 60 "Sunucu güncelleniyor" || exit 0
    while kill -0 "$MAINPID" 2>/dev/null; do sleep 1; done
  '';
in
{
  users.groups.fetih = { };
  users.users.fetih = {
    isSystemUser = true;
    group = "fetih";
  };

  systemd.services.fetih-account = {
    description = "Fetih Account Server";
    after = [ "mysql.service" ];
    requires = [ "mysql.service" ];
    wantedBy = [ "multi-user.target" ];
    unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/first-admin";
    environment = db "FETIH_ACCOUNT_Database__" "fetih_account" // logging "FETIH_ACCOUNT_" "account" // {
      FETIH_ACCOUNT_Logging__PacketTrace__All = "false";
      FETIH_ACCOUNT_FirstAdminFile = "/run/credentials/fetih-account.service/first-admin";
    };
    serviceConfig = hardened // {
      ExecStart = "${packages.fetih-account}/bin/Fetih.Account";
      LoadCredential = "first-admin:/var/lib/fetih/secrets/first-admin";
      LogsDirectory = "fetih/account";
      MemoryMax = "384M";
    };
  };

  # The baseline realm row has a local address; point it at this host once the account
  # server has created the table
  systemd.services.fetih-realm = {
    description = "Set the Altay realm address";
    after = [ "fetih-account.service" ];
    wants = [ "fetih-account.service" ];
    wantedBy = [ "multi-user.target" ];
    serviceConfig = {
      Type = "oneshot";
      RemainAfterExit = true;
      User = "fetih";
    };
    script = ''
      for _ in $(seq 60); do
        if ${pkgs.mariadb}/bin/mariadb -Nse "SELECT 1 FROM information_schema.tables WHERE table_schema='fetih_account' AND table_name='realm'" | grep -q 1; then
          ${pkgs.mariadb}/bin/mariadb fetih_account -e "UPDATE realm SET GameIPAddress = '163.5.53.47', GamePort = 5816, RpcIPAddress = '127.0.0.1', RpcPort = 5817 WHERE Name = 'Altay'"
          exit 0
        fi
        sleep 2
      done
      exit 1
    '';
  };

  systemd.services.fetih-game = {
    description = "Fetih Game Server (Altay)";
    after = [ "mysql.service" "fetih-account.service" ];
    requires = [ "mysql.service" ];
    wantedBy = [ "multi-user.target" ];
    environment = db "FETIH_GAME_Database__" "fetih_game" // db "FETIH_GAME_AccountDatabase__" "fetih_account"
      // logging "FETIH_GAME_" "game" // {
      FETIH_GAME_GameNetwork__IPAddress = "0.0.0.0";
      FETIH_GAME_GameNetwork__Port = "5816";
      FETIH_GAME_RpcNetwork__IPAddress = "127.0.0.1";
      FETIH_GAME_RpcNetwork__Port = "5817";
      FETIH_GAME_Maps__ClientDirectory = "${client}/built";
      FETIH_GAME_Data__Directory = "${gameSource}/Data";
      FETIH_GAME_Logging__PacketTrace__All = "false";
    };
    serviceConfig = hardened // {
      ExecStart = "${packages.fetih-game}/bin/Fetih.Game";
      ExecStop = stopGame;
      TimeoutStopSec = "120s";
      LogsDirectory = "fetih/game";
      MemoryMax = "2560M";
    };
  };

  systemd.services.fetih-web = {
    description = "Fetih Web Server";
    after = [ "mysql.service" ];
    requires = [ "mysql.service" ];
    wantedBy = [ "multi-user.target" ];
    environment = db "FETIH_WEB_Database__" "fetih_game" // db "FETIH_WEB_AccountDatabase__" "fetih_account"
      // logging "FETIH_WEB_" "web" // {
      FETIH_WEB_Web__Urls = "http://127.0.0.1:5820";
      FETIH_WEB_Web__SecureCookies = "true";
      FETIH_WEB_Web__ForwardedHeaders = "true";
      FETIH_WEB_Web__StudioReadOnly = "true";
      FETIH_WEB_GameRpc__Hostname = "127.0.0.1";
      FETIH_WEB_GameRpc__Port = "5817";
      FETIH_WEB_Paths__DataDirectory = "${gameSource}/Data";
      FETIH_WEB_Paths__ClientDirectory = "${client}/built";
      FETIH_WEB_Paths__AssetsDirectory = "${client}/assets";
      FETIH_WEB_Paths__KeysDirectory = "/var/lib/fetih/web-keys";
      FETIH_WEB_Paths__TileCacheDirectory = "/var/cache/fetih/tiles";
      FETIH_WEB_Paths__TileCacheMaxBytes = "734003200";
      LD_LIBRARY_PATH = lib.makeLibraryPath [ pkgs.stdenv.cc.cc.lib pkgs.zlib pkgs.fontconfig pkgs.freetype ];
    };
    serviceConfig = hardened // {
      ExecStart = "${packages.fetih-web}/bin/Fetih.Web";
      LogsDirectory = "fetih/web";
      StateDirectory = "fetih/web-keys";
      StateDirectoryMode = "0700";
      CacheDirectory = "fetih/tiles";
      MemoryMax = "768M";
    };
  };

  services.caddy = {
    enable = true;
    virtualHosts."fetihoyun.com".extraConfig = ''
      encode zstd gzip
      reverse_proxy 127.0.0.1:5820
    '';
  };
}
