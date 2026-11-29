namespace Fetih.Core.Logging;

using System.Text.Json;
using System.Threading.Channels;
using Serilog.Core;
using Serilog.Events;

// Non-blocking Serilog sink that batches structured events into SQLite (WAL) every ~1.5s.
public sealed class SqliteLogSink : ILogEventSink, IDisposable
{
    private readonly string path;
    private readonly string server;
    private readonly int retainDays;
    private readonly Channel<LogRow> channel;
    private readonly Task worker;
    private DateTime lastPrune = DateTime.UtcNow;

    public SqliteLogSink(string path, string server, int retainDays)
    {
        this.path = path;
        this.server = server;
        this.retainDays = retainDays;
        SqliteLogStore.Initialize(path);

        this.channel = Channel.CreateBounded<LogRow>(new BoundedChannelOptions(16384)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        this.worker = Task.Run(this.LoopAsync);
    }

    public void Emit(LogEvent logEvent)
    {
        string ev = TryString(logEvent, "Event");
        uint? accountId = TryUInt(logEvent, "AccountId") ?? TryUInt(logEvent, "ActorAccountId");
        uint? charId = TryUInt(logEvent, "CharacterId");
        string dataJson = BuildDataJson(logEvent);

        this.channel.Writer.TryWrite(new LogRow(
            logEvent.Timestamp.ToUnixTimeSeconds(),
            this.server,
            LevelName(logEvent.Level),
            ev,
            logEvent.RenderMessage(),
            accountId,
            charId,
            dataJson,
            logEvent.Exception?.ToString()));
    }

    private async Task LoopAsync()
    {
        var batch = new List<LogRow>(512);
        var reader = this.channel.Reader;

        while (await reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (batch.Count < 512 && reader.TryRead(out var row))
                batch.Add(row);

            if (batch.Count > 0)
            {
                try
                {
                    SqliteLogStore.InsertLogs(this.path, batch);
                    if (this.retainDays > 0 && DateTime.UtcNow - this.lastPrune > TimeSpan.FromHours(6))
                    {
                        this.lastPrune = DateTime.UtcNow;
                        SqliteLogStore.Prune(this.path, this.retainDays);
                    }
                }
                catch
                {
                    // Never crash the server if SQLite is temporarily locked
                }
                batch.Clear();
            }

            if (!reader.Completion.IsCompleted)
                await Task.Delay(1500).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        this.channel.Writer.TryComplete();
        try { this.worker.Wait(TimeSpan.FromSeconds(5)); } catch { }
    }

    private static string LevelName(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => "trace",
        LogEventLevel.Debug => "debug",
        LogEventLevel.Information => "info",
        LogEventLevel.Warning => "warn",
        LogEventLevel.Error => "error",
        LogEventLevel.Fatal => "fatal",
        _ => "info",
    };

    private static string TryString(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var v) && v is ScalarValue sv ? sv.Value?.ToString() : null;

    private static uint? TryUInt(LogEvent e, string name)
    {
        if (!e.Properties.TryGetValue(name, out var v) || v is not ScalarValue { Value: not null } sv)
            return null;
        return sv.Value switch
        {
            uint u => u,
            int i when i >= 0 => (uint)i,
            long l when l >= 0 && l <= uint.MaxValue => (uint)l,
            ulong ul when ul <= uint.MaxValue => (uint)ul,
            _ => uint.TryParse(sv.Value.ToString(), out uint parsed) ? parsed : null,
        };
    }

    private static string BuildDataJson(LogEvent e)
    {
        Dictionary<string, object> dict = null;
        foreach (var (k, v) in e.Properties)
        {
            if (k is "Server" or "Event" or "SourceContext" or "AccountId" or "CharacterId")
                continue;
            dict ??= new Dictionary<string, object>();
            dict[k] = v is ScalarValue sv ? sv.Value : v.ToString();
        }
        return dict == null ? null : JsonSerializer.Serialize(dict);
    }
}
