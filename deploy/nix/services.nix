{ pkgs, lib, self, prod, ... }:
let
  skiaLibPath = lib.makeLibraryPath [
    pkgs.stdenv.cc.cc.lib
    pkgs.zlib
    pkgs.fontconfig
    pkgs.freetype
  ];
  hardened = {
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
  socket = "/run/mysqld/mysqld.sock";
  prodPackages = prod.packages.x86_64-linux;

  # prod runs the latest v* tag (prod.rev), test runs main. Staging gets the writable Studio
  # checkout and is staff only.
  envs = {
    prod = {
      realm = "Altay";
      packages = prodPackages;
      schema = "fetih_game";
      gamePort = 5816;
      rpcPort = 5817;
      metricsPort = 9818;
      webPort = 5820;
      dataRoot = "/var/lib/fetih/repos/prod";
      staging = false;
      retainDays = 14;
      gameMemory = "2560M";
      webMemory = "768M";
      tileCacheMaxBytes = 734003200;
      countdown = 60;
    };
    test = {
      realm = "Mihenk";
      packages = self.packages.x86_64-linux;
      schema = "fetih_game_test";
      gamePort = 5826;
      rpcPort = 5827;
      metricsPort = 9828;
      webPort = 5821;
      dataRoot = "/var/lib/fetih/studio";
      staging = true;
      retainDays = 3;
      gameMemory = "1024M";
      webMemory = "512M";
      tileCacheMaxBytes = 314572800;
      countdown = 0;
    };
  };

  extraGroups = e: [ "fetih-logs" ] ++ lib.optional e.staging "fetih-test";

  # Players get a countdown; ExecStop then waits for the game to exit on its own
  stopGame = env: e: pkgs.writeShellScript "fetih-${env}-game-stop" ''
    ${e.packages.fetih-web}/bin/Fetih.Web shutdown-game 127.0.0.1 ${toString e.rpcPort} ${toString e.countdown} "Sunucu güncelleniyor" || exit 0
    while kill -0 "$MAINPID" 2>/dev/null; do sleep 1; done
  '';

  gameService = env: e: {
    description = "Fetih ${env} Game Server (${e.realm})";
    after = [ "mysql.service" "fetih-db-grants.service" "fetih-account.service" ];
    requires = [ "mysql.service" ];
    wantedBy = [ "multi-user.target" ];
    environment = {
      FETIH_GAME_Database__Hostname = socket;
      FETIH_GAME_Database__Schema = e.schema;
      FETIH_GAME_Database__Username = "fetih-${env}-game";
      FETIH_GAME_Database__Password = "";
      FETIH_GAME_AccountDatabase__Hostname = socket;
      FETIH_GAME_AccountDatabase__Schema = "fetih_account";
      FETIH_GAME_AccountDatabase__Username = "fetih-${env}-game";
      FETIH_GAME_AccountDatabase__Password = "";
      FETIH_GAME_GameNetwork__IPAddress = "0.0.0.0";
      FETIH_GAME_GameNetwork__Port = toString e.gamePort;
      FETIH_GAME_RpcNetwork__IPAddress = "127.0.0.1";
      FETIH_GAME_RpcNetwork__Port = toString e.rpcPort;
      FETIH_GAME_Metrics__IPAddress = "127.0.0.1";
      FETIH_GAME_Metrics__Port = toString e.metricsPort;
      FETIH_GAME_Maps__ClientDirectory = "/var/lib/fetih/client/built";
      FETIH_GAME_Data__Directory = "${e.dataRoot}/src/Fetih.Game/Data";
      FETIH_GAME_Logging__Directory = "/var/lib/fetih/logs/${env}/game";
      FETIH_GAME_Logging__Level = "info";
      FETIH_GAME_Logging__ConsoleLevel = "warn";
      FETIH_GAME_Logging__RetainDays = toString e.retainDays;
      FETIH_GAME_Logging__PacketTrace__All = "false";
    };
    serviceConfig = hardened // {
      User = "fetih-${env}-game";
      Group = "fetih-${env}-game";
      SupplementaryGroups = extraGroups e;
      ExecStart = "${e.packages.fetih-game}/bin/Fetih.Game";
      TimeoutStopSec = if e.countdown > 0 then "${toString (e.countdown + 60)}s" else "30s";
      ReadWritePaths = [ "/var/lib/fetih/logs/${env}/game" ];
      ReadOnlyPaths = [ "/run/mysqld" "/var/lib/fetih/client/built" e.dataRoot ];
      MemoryMax = e.gameMemory;
    } // lib.optionalAttrs (e.countdown > 0) {
      ExecStop = stopGame env e;
    };
  };

  webService = env: e: {
    description = "Fetih ${env} Web Server";
    after = [ "mysql.service" "fetih-db-grants.service" ];
    requires = [ "mysql.service" ];
    wantedBy = [ "multi-user.target" ];
    environment = {
      FETIH_WEB_Database__Hostname = socket;
      FETIH_WEB_Database__Schema = e.schema;
      FETIH_WEB_Database__Username = "fetih-${env}-web";
      FETIH_WEB_Database__Password = "";
      FETIH_WEB_AccountDatabase__Hostname = socket;
      FETIH_WEB_AccountDatabase__Schema = "fetih_account";
      FETIH_WEB_AccountDatabase__Username = "fetih-${env}-web";
      FETIH_WEB_AccountDatabase__Password = "";
      FETIH_WEB_Web__Urls = "http://127.0.0.1:${toString e.webPort}";
      FETIH_WEB_Web__SecureCookies = "true";
      FETIH_WEB_Web__ForwardedHeaders = "true";
      FETIH_WEB_Web__StaffOnly = lib.boolToString e.staging;
      FETIH_WEB_Web__StudioReadOnly = lib.boolToString (!e.staging);
      FETIH_WEB_GameRpc__Hostname = "127.0.0.1";
      FETIH_WEB_GameRpc__Port = toString e.rpcPort;
      FETIH_WEB_Observability__Environment = env;
      FETIH_WEB_Paths__DataDirectory = "${e.dataRoot}/src/Fetih.Game/Data";
      FETIH_WEB_Paths__ClientDirectory = "/var/lib/fetih/client/built";
      FETIH_WEB_Paths__AssetsDirectory = "/var/lib/fetih/client/assets";
      FETIH_WEB_Paths__KeysDirectory = "/var/lib/fetih/secrets/web-keys-${env}";
      FETIH_WEB_Paths__TileCacheDirectory = "/var/lib/fetih/tiles/${env}";
      FETIH_WEB_Paths__TileCacheMaxBytes = toString e.tileCacheMaxBytes;
      FETIH_WEB_Logging__Directory = "/var/lib/fetih/logs/${env}/web";
      FETIH_WEB_Logging__ConsoleLevel = "warn";
      FETIH_WEB_Logging__RetainDays = toString e.retainDays;
      LD_LIBRARY_PATH = skiaLibPath;
    };
    path = [ pkgs.git ];
    serviceConfig = hardened // {
      User = "fetih-${env}-web";
      Group = "fetih-${env}-web";
      SupplementaryGroups = extraGroups e;
      ExecStart = "${e.packages.fetih-web}/bin/Fetih.Web";
      ReadWritePaths = [
        "/var/lib/fetih/logs/${env}/web"
        "/var/lib/fetih/secrets/web-keys-${env}"
        "/var/lib/fetih/tiles/${env}"
      ] ++ lib.optional e.staging e.dataRoot;
      ReadOnlyPaths = [
        "/run/mysqld"
        "/var/lib/fetih/client/built"
        "/var/lib/fetih/client/assets"
      ] ++ lib.optional (!e.staging) e.dataRoot;
      MemoryMax = e.webMemory;
    };
  };

  systemUser = groups: { isSystemUser = true; extraGroups = groups; };
in
{
  users.groups = lib.genAttrs [
    "fetih-logs" "fetih-test" "fetih-account" "fetih-deploy" "fetih-backup"
    "fetih-prod-game" "fetih-prod-web" "fetih-test-game" "fetih-test-web"
  ] (_: {});

  users.users = lib.mapAttrs (name: u: u // { group = name; }) ({
    fetih-account = systemUser [ "fetih-logs" ];
    fetih-deploy = systemUser [ "fetih-test" ];
    fetih-backup = systemUser [ "fetih-logs" ];
  } // lib.concatMapAttrs (env: e: {
    "fetih-${env}-game" = systemUser (extraGroups e);
    "fetih-${env}-web" = systemUser (extraGroups e);
  }) envs);

  systemd.services = {
    fetih-account = {
      description = "Fetih Account Server";
      after = [ "mysql.service" "fetih-db-grants.service" ];
      requires = [ "mysql.service" ];
      wantedBy = [ "multi-user.target" ];
      unitConfig.ConditionPathExists = "/var/lib/fetih/secrets/first-admin";
      environment = {
        FETIH_ACCOUNT_Database__Hostname = socket;
        FETIH_ACCOUNT_Database__Schema = "fetih_account";
        FETIH_ACCOUNT_Database__Username = "fetih-account";
        FETIH_ACCOUNT_Database__Password = "";
        FETIH_ACCOUNT_Metrics__IPAddress = "127.0.0.1";
        FETIH_ACCOUNT_Metrics__Port = "9819";
        FETIH_ACCOUNT_Logging__Directory = "/var/lib/fetih/logs/shared/account";
        FETIH_ACCOUNT_Logging__Level = "info";
        FETIH_ACCOUNT_Logging__ConsoleLevel = "warn";
        FETIH_ACCOUNT_Logging__RetainDays = "14";
        FETIH_ACCOUNT_Logging__PacketTrace__All = "false";
        FETIH_ACCOUNT_FirstAdminFile = "/run/credentials/fetih-account.service/first-admin";
      };
      serviceConfig = hardened // {
        User = "fetih-account";
        Group = "fetih-account";
        SupplementaryGroups = [ "fetih-logs" ];
        ExecStart = "${prodPackages.fetih-account}/bin/Fetih.Account";
        LoadCredential = "first-admin:/var/lib/fetih/secrets/first-admin";
        ReadWritePaths = [ "/var/lib/fetih/logs/shared/account" ];
        ReadOnlyPaths = [ "/run/mysqld" ];
        MemoryMax = "384M";
      };
    };
  } // lib.concatMapAttrs (env: e: {
    "fetih-${env}-game" = gameService env e;
    "fetih-${env}-web" = webService env e;
  }) envs;

  services.caddy = {
    enable = true;
    extraConfig = ''
      (grafana) {
        redir /grafana /grafana/ permanent
        handle /grafana/* {
          forward_auth {args[0]} {
            uri /auth/check
            copy_headers X-Webauth-User
          }
          reverse_proxy 127.0.0.1:3000
        }
      }

      fetihoyun.com {
        import grafana 127.0.0.1:5820
        handle /_deploy {
          reverse_proxy 127.0.0.1:9830
        }
        handle {
          encode zstd gzip
          reverse_proxy 127.0.0.1:5820
        }
      }

      mihenk.fetihoyun.com {
        import grafana 127.0.0.1:5821
        handle {
          encode zstd gzip
          reverse_proxy 127.0.0.1:5821
        }
      }
    '';
  };
}
