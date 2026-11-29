namespace Fetih.Core.Logging;

public class LoggingConfiguration
{
    public string Level { get; set; } = "info";

    // Terminal / journald only receives errors and crashes by default
    public string ConsoleLevel { get; set; } = "error";

    public Dictionary<string, string> Overrides { get; set; } = new();

    // Shared SQLite database for logs and player activity telemetry
    public string DatabasePath { get; set; } = "logs.db";

    // Legacy fallback if DatabasePath is empty
    public string Directory { get; set; } = "logs";

    public int RetainDays { get; set; } = 90;

    public PacketTraceConfiguration PacketTrace { get; set; } = new();

    public string ResolveDatabasePath()
    {
        if (!string.IsNullOrWhiteSpace(this.DatabasePath))
            return Path.GetFullPath(this.DatabasePath, AppContext.BaseDirectory);
        return Path.GetFullPath(Path.Combine(this.Directory ?? "logs", "logs.db"), AppContext.BaseDirectory);
    }
}

public class PacketTraceConfiguration
{
    public bool All { get; set; }
    public List<uint> Accounts { get; set; } = new();
    public List<string> IPs { get; set; } = new();
}
