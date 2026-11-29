namespace Fetih.Core.Logging;

using Serilog;
using Serilog.Core;
using Serilog.Events;

public static class LogSetup
{
    public static LoggingLevelSwitch Level { get; } = new LoggingLevelSwitch();

    public const string PacketTraceSource = "Fetih.Network.Sockets.PacketTrace";

    public static void Configure(string server, LoggingConfiguration config)
    {
        config ??= new LoggingConfiguration();
        Level.MinimumLevel = LogLevels.Parse(config.Level);

        var logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(Level)
            .Enrich.WithProperty("Server", server)
            .Enrich.FromLogContext();

        foreach (var entry in config.Overrides)
            logger.MinimumLevel.Override(entry.Key, LogLevels.Parse(entry.Value));

        logger.MinimumLevel.Override(PacketTraceSource, LogEventLevel.Verbose);

        // Terminal / journald only sees errors and crashes (no duplicate normal logs)
        var consoleLevel = string.IsNullOrWhiteSpace(config.ConsoleLevel)
            ? LogEventLevel.Error
            : LogLevels.Parse(config.ConsoleLevel);

        logger.WriteTo.Logger(console => console
            .Filter.ByExcluding(Serilog.Filters.Matching.FromSource(PacketTraceSource))
            .WriteTo.Console(
                new ConsoleLogFormatter(colors: !Console.IsOutputRedirected),
                restrictedToMinimumLevel: consoleLevel));

        string dbPath = config.ResolveDatabasePath();
        logger.WriteTo.Sink(new SqliteLogSink(dbPath, server, config.RetainDays));

        Log.Logger = logger.CreateLogger();
        LogEvents.For(typeof(LogSetup), LogEvents.ServerStart)
            .Information("Server starting ({Version})", BuildVersion.Current);
        AppDomain.CurrentDomain.ProcessExit += (s, e) =>
        {
            LogEvents.For(typeof(LogSetup), LogEvents.ServerStop).Information("Server stopping");
            Log.CloseAndFlush();
        };
    }
}
