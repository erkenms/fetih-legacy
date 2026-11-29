{ pkgs, ... }:
{
  system.stateVersion = "25.05";

  networking.hostName = "fetih";
  time.timeZone = "Europe/Istanbul";

  nix = {
    settings.experimental-features = [ "nix-command" "flakes" ];
    gc = {
      automatic = true;
      dates = "weekly";
      options = "--delete-older-than 14d";
    };
  };

  services.openssh = {
    enable = true;
    settings = {
      PasswordAuthentication = false;
      PermitRootLogin = "prohibit-password";
    };
  };

  users.users.root.openssh.authorizedKeys.keys = [
    "sk-ecdsa-sha2-nistp256@openssh.com AAAAInNrLWVjZHNhLXNoYTItbmlzdHAyNTZAb3BlbnNzaC5jb20AAAAIbmlzdHAyNTYAAABBBCM7xI1lUjvBp2L6kB4e3smry9UzuaTFsxEjdIse6EcFY3eZLlNbrTGAFV+oysvh8GckVuNmAXswW0SJAermwlEAAAAEc3NoOg== erkenms@MacbookAir"
  ];

  networking.firewall = {
    enable = true;
    allowedTCPPorts = [ 22 80 443 9960 5816 ];
    allowedUDPPorts = [ 443 ];
  };

  environment.systemPackages = with pkgs; [
    duckdb
    git
    jq
    rclone
    zstd
  ];

  systemd.tmpfiles.rules = [
    "d /var/lib/fetih 0755 root root -"
    "d /var/lib/fetih/secrets 0711 root root -"
    "d /var/lib/fetih/client 0755 root root -"
  ];
}
