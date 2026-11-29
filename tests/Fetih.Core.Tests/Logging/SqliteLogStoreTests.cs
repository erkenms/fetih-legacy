namespace Fetih.Core.Tests.Logging;

using Fetih.Core.Logging;
using Xunit;

public sealed class SqliteLogStoreTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"fetih-log-test-{Guid.NewGuid():N}.db");

    [Fact]
    public void InsertsLogsAndUpsertsActivityBuckets()
    {
        SqliteLogStore.Initialize(this.path);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long bucket = (now / 300) * 300;

        SqliteLogStore.InsertLogs(this.path, [
            new LogRow(now, "game", "info", "player.login", "Logged in", 1, 1001, null, null),
        ]);
        SqliteLogStore.UpsertActivity(this.path, [
            new ActivityRow(1001, bucket, 1002, 5, 10, 3, 1, 500, 2),
        ]);
        SqliteLogStore.UpsertActivity(this.path, [
            new ActivityRow(1001, bucket, 1002, 4, 8, 2, 0, 300, 1),
        ]);

        using var conn = SqliteLogStore.Open(this.path, readOnly: true);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM logs WHERE event = 'player.login' AND character_id = 1001";
        Assert.Equal(1L, cmd.ExecuteScalar());

        cmd.CommandText = "SELECT kills, attacks, silver_gained FROM activity_5m WHERE character_id = 1001";
        using var r = cmd.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal(9, r.GetInt32(0));
        Assert.Equal(18, r.GetInt32(1));
        Assert.Equal(800, r.GetInt64(2));
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            if (File.Exists(this.path + suffix))
                try { File.Delete(this.path + suffix); } catch { }
        }
    }
}
