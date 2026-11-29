namespace Fetih.Game.States;

// Aggregates player actions into 5-minute UTC buckets and flushes them to SQLite (activity_5m)
// for anti-bot scoring and LLM review, with zero DB work on the game loop.
public static class ActivityTracker
{
    private sealed class Bucket
    {
        public uint MapId;
        public int Kills;
        public int Attacks;
        public int Jumps;
        public int Chats;
        public long SilverGained;
        public int ItemsLooted;
    }

    private static ConcurrentDictionary<(uint CharId, long BucketUtc), Bucket> Pending = new();

    private static Bucket Get(Client client)
    {
        var ch = client?.Character;
        if (ch == null)
            return null;
        long bucket = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 300) * 300;
        var b = Pending.GetOrAdd((ch.CharacterID, bucket), _ => new Bucket());
        b.MapId = ch.MapID;
        return b;
    }

    public static void Kill(Client client)
    {
        if (Get(client) is { } b)
            Interlocked.Increment(ref b.Kills);
    }

    public static void Attack(Client client)
    {
        if (Get(client) is { } b)
            Interlocked.Increment(ref b.Attacks);
    }

    public static void Jump(Client client)
    {
        if (Get(client) is { } b)
            Interlocked.Increment(ref b.Jumps);
    }

    public static void Chat(Client client)
    {
        if (Get(client) is { } b)
            Interlocked.Increment(ref b.Chats);
    }

    public static void Loot(Client client, uint silver = 0, int items = 0)
    {
        if (Get(client) is not { } b)
            return;
        if (silver > 0)
            Interlocked.Add(ref b.SilverGained, silver);
        if (items > 0)
            Interlocked.Add(ref b.ItemsLooted, items);
    }

    public static void Flush()
    {
        string path = SqliteLogStore.CurrentPath;
        if (string.IsNullOrEmpty(path) || Pending.IsEmpty)
            return;

        var snapshot = Interlocked.Exchange(ref Pending, new ConcurrentDictionary<(uint, long), Bucket>());
        if (snapshot.IsEmpty)
            return;

        var rows = new List<ActivityRow>(snapshot.Count);
        foreach (var ((charId, bucketUtc), b) in snapshot)
            rows.Add(new ActivityRow(charId, bucketUtc, b.MapId, b.Kills, b.Attacks, b.Jumps, b.Chats, b.SilverGained, b.ItemsLooted));

        try { SqliteLogStore.UpsertActivity(path, rows); }
        catch { }
    }

    public static async Task RunAsync(TimeSpan interval, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            Flush();
    }
}
