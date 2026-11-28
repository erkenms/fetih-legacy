{
  description = "Fetih Conquer Online 5619 server and NixOS host";

  inputs = {
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
    disko = {
      url = "github:nix-community/disko";
      inputs.nixpkgs.follows = "nixpkgs";
    };
  };

  outputs = { self, nixpkgs, disko }:
    let
      mkPackages = system:
        let
          pkgs = nixpkgs.legacyPackages.${system};
          fs = pkgs.lib.fileset;
          shared = [
            ./src/Fetih.Core
            ./src/Fetih.Network
            ./src/Fetih.Shared
          ];
          mkDotnet = { pname, projectFile, runtime, roots }:
            pkgs.buildDotnetModule {
              inherit pname projectFile;
              version = "0.1.0";
              src = fs.toSource {
                root = ./.;
                fileset = fs.unions roots;
              };
              nugetDeps = ./deploy/nix/deps.json;
              dotnet-sdk = pkgs.dotnetCorePackages.sdk_11_0;
              dotnet-runtime = runtime;
              dotnetFlags = [ "-p:TargetFramework=net11.0" ];
              selfContainedBuild = false;
            };
        in
        {
          fetih-account = mkDotnet {
            pname = "Fetih.Account";
            projectFile = "src/Fetih.Account/Fetih.Account.csproj";
            runtime = pkgs.dotnetCorePackages.aspnetcore_11_0;
            roots = shared ++ [
              ./src/Fetih.Account
              ./sql/fetih_account.sql
              ./sql/migrations/account
            ];
          };
          fetih-game = mkDotnet {
            pname = "Fetih.Game";
            projectFile = "src/Fetih.Game/Fetih.Game.csproj";
            runtime = pkgs.dotnetCorePackages.aspnetcore_11_0;
            roots = shared ++ [
              ./src/Fetih.Game
              ./sql/fetih_game.sql
              ./sql/migrations/game
            ];
          };
          fetih-web = mkDotnet {
            pname = "Fetih.Web";
            projectFile = "src/Fetih.Web/Fetih.Web.csproj";
            runtime = pkgs.dotnetCorePackages.aspnetcore_11_0;
            roots = shared ++ [
              ./src/Fetih.Account
              ./src/Fetih.Game
              ./src/Fetih.TestClient
              ./src/Fetih.Web
              ./sql/fetih_account.sql
              ./sql/fetih_game.sql
              ./sql/migrations
            ];
          };
        };
    in
    {
      packages.x86_64-linux = mkPackages "x86_64-linux";
      packages.aarch64-linux = mkPackages "aarch64-linux";

      nixosConfigurations.fetih = nixpkgs.lib.nixosSystem {
        system = "x86_64-linux";
        # fetih-deploy writes the latest v* tag's commit to prod.rev; reading it needs --impure
        specialArgs = {
          inherit self;
          prod =
            let rev = "/var/lib/fetih/deploy/prod.rev";
            in if builtins.pathExists rev
              then builtins.getFlake "github:erkenms/fetih/${nixpkgs.lib.fileContents rev}"
              else self;
        };
        modules = [
          disko.nixosModules.disko
          ./deploy/nix/disko.nix
          ./deploy/nix/hardware.nix
          ./deploy/nix/configuration.nix
          ./deploy/nix/database.nix
          ./deploy/nix/services.nix
          ./deploy/nix/observability.nix
          ./deploy/nix/backups.nix
          ./deploy/nix/deploy.nix
        ];
      };
    };
}
