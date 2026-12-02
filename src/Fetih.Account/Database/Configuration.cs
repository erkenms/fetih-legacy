namespace Fetih.Account.Database;

using Fetih.Core.Logging;
using Microsoft.Extensions.Configuration;

public class ServerConfiguration
{
    public DatabaseConfiguration Database { get; set; }
    public NetworkConfiguration Network { get; set; }
    public LoggingConfiguration Logging { get; set; }
    public string FirstAdminFile { get; set; }
    public RealmConfiguration Realm { get; set; }

    public class RealmConfiguration
    {
        public string Name { get; set; } = "Altay";
        // Another name the client may send for this realm (a dev server list's "Mihenk-1")
        public string ClientName { get; set; }
        public string GameIPAddress { get; set; }
        public uint? GamePort { get; set; }
        public string RpcIPAddress { get; set; }
        public uint? RpcPort { get; set; }
    }

    public class DatabaseConfiguration
    {
        public string Path { get; set; } = "account.db";
    }

    public class NetworkConfiguration
    {
        public string IPAddress { get; set; }
        public int Port { get; set; }
        public int MaxConn { get; set; }

        // Connections from one IP address: more at once, or more attempts in a
        // minute, blocks the address for 15 minutes
        public int MaxConnPerIP { get; set; } = 10;
        public int MaxAttemptsPerMinute { get; set; } = 15;

        // Time a connection may stay open before logging in. The account server
        // never marks a connection logged in (it redirects the client within
        // seconds), so this caps its connections.
        public int LoginTimeoutSeconds { get; set; } = 60;
    }

    public ServerConfiguration(string[] args)
    {
        new ConfigurationBuilder()
            .AddJsonFile("Fetih.Account.config")
            .AddEnvironmentVariables("FETIH_ACCOUNT_")
            .AddCommandLine(args)
            .Build()
            .Bind(this);
    }

    public bool Valid =>
        this.Database != null &&
        this.Network != null;
}
