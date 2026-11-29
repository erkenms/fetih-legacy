namespace Fetih.Web.Features.Analytics;

using System.Text.Json;
using Fetih.Core.Logging;
using Fetih.Web.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AccountDbContext = Fetih.Account.Database.ServerDbContext;
using GameDbContext = Fetih.Game.Database.ServerDbContext;

public sealed record AdminStats(
    int TotalAccounts,
    int BannedAccounts,
    int Reg24h,
    int Reg7d,
    int Reg30d,
    int Active24h,
    int Active7d,
    int Active30d,
    int TotalCharacters,
    int NewChars24h,
    int NewChars7d,
    int NewChars30d,
    int TotalGuilds,
    ulong TotalSilver,
    ulong TotalCp,
    (string ClassName, int Count)[] Classes,
    DbWebAudit[] RecentAudit);

public sealed record LogEntry(
    long Id,
    DateTime Timestamp,
    string Server,
    string Level,
    string? Event,
    string Message,
    uint? AccountId,
    uint? CharacterId,
    string? DataJson,
    string? Exception);

public sealed record BotCandidate(
    uint CharacterId,
    uint? AccountId,
    string Name,
    byte Level,
    int Score,
    double Hours24h,
    double Hours7d,
    int LongestStreakMinutes,
    int Kills7d,
    int Attacks7d,
    int Jumps7d,
    int Chats7d,
    string[] Flags);

public sealed class AdminAnalyticsService(
    WebConfiguration config,
    IDbContextFactory<WebDbContext> webDbFactory,
    IMemoryCache cache)
{
    public string LogDbPath => config.Logging.ResolveDatabasePath();

    public async Task<AdminStats> GetStatsAsync(CancellationToken ct = default)
    {
        return (await cache.GetOrCreateAsync("admin:stats", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
            var now = DateTime.UtcNow;
            var d1 = now.AddHours(-24);
            var d7 = now.AddDays(-7);
            var d30 = now.AddDays(-30);

            await using var accDb = new AccountDbContext();
            int totalAcc = await accDb.Accounts.CountAsync(ct);
            int bannedAcc = await accDb.Accounts.CountAsync(a => a.StatusID == 5, ct);
            int reg24 = await accDb.Accounts.CountAsync(a => a.Registered >= d1, ct);
            int reg7 = await accDb.Accounts.CountAsync(a => a.Registered >= d7, ct);
            int reg30 = await accDb.Accounts.CountAsync(a => a.Registered >= d30, ct);

            int act24 = await accDb.Logins.Where(l => l.Timestamp >= d1).Select(l => l.AccountID).Distinct().CountAsync(ct);
            int act7 = await accDb.Logins.Where(l => l.Timestamp >= d7).Select(l => l.AccountID).Distinct().CountAsync(ct);
            int act30 = await accDb.Logins.Where(l => l.Timestamp >= d30).Select(l => l.AccountID).Distinct().CountAsync(ct);

            await using var gameDb = new GameDbContext();
            var chars = await gameDb.Characters.AsNoTracking()
                .Select(c => new { c.Registered, c.Silver, c.StoredSilver, c.Jewels, c.CurrentClass })
                .ToArrayAsync(ct);
            int guilds = await gameDb.Syndicates.CountAsync(ct);

            ulong silver = 0, cp = 0;
            int new24 = 0, new7 = 0, new30 = 0;
            var classCounts = new Dictionary<string, int>();
            foreach (var c in chars)
            {
                silver += (ulong)c.Silver + c.StoredSilver;
                cp += c.Jewels;
                if (c.Registered >= d1) new24++;
                if (c.Registered >= d7) new7++;
                if (c.Registered >= d30) new30++;
                string cls = ClassLineName(c.CurrentClass);
                classCounts[cls] = classCounts.GetValueOrDefault(cls) + 1;
            }

            await using var webDb = await webDbFactory.CreateDbContextAsync(ct);
            var recentAudit = await webDb.Audit.AsNoTracking()
                .OrderByDescending(x => x.ID)
                .Take(10)
                .ToArrayAsync(ct);

            return new AdminStats(
                totalAcc, bannedAcc, reg24, reg7, reg30,
                act24, act7, act30,
                chars.Length, new24, new7, new30, guilds,
                silver, cp,
                classCounts.OrderByDescending(kv => kv.Value).Select(kv => (kv.Key, kv.Value)).ToArray(),
                recentAudit);
        }))!;
    }

    public LogEntry[] QueryLogs(
        string? server, string? level, string? ev, uint? accountId, uint? characterId, string? q, int limit = 150)
    {
        if (!File.Exists(this.LogDbPath))
            return [];

        using var conn = SqliteLogStore.Open(this.LogDbPath, readOnly: true);
        using var cmd = conn.CreateCommand();
        var where = new List<string>();
        if (!string.IsNullOrWhiteSpace(server))
        {
            where.Add("server = $server");
            cmd.Parameters.AddWithValue("$server", server.Trim());
        }
        if (!string.IsNullOrWhiteSpace(level))
        {
            where.Add("level = $level");
            cmd.Parameters.AddWithValue("$level", level.Trim());
        }
        if (!string.IsNullOrWhiteSpace(ev))
        {
            where.Add("event LIKE $ev");
            cmd.Parameters.AddWithValue("$ev", "%" + ev.Trim() + "%");
        }
        if (accountId.HasValue)
        {
            where.Add("account_id = $acc");
            cmd.Parameters.AddWithValue("$acc", (long)accountId.Value);
        }
        if (characterId.HasValue)
        {
            where.Add("character_id = $ch");
            cmd.Parameters.AddWithValue("$ch", (long)characterId.Value);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            where.Add("(msg LIKE $q OR data_json LIKE $q OR exc LIKE $q)");
            cmd.Parameters.AddWithValue("$q", "%" + q.Trim() + "%");
        }

        string clause = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";
        cmd.CommandText = $"""
            SELECT id, ts, server, level, event, msg, account_id, character_id, data_json, exc
            FROM logs
            {clause}
            ORDER BY id DESC
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 500));

        var list = new List<LogEntry>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new LogEntry(
                r.GetInt64(0),
                DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(1)).UtcDateTime,
                r.GetString(2),
                r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.GetString(5),
                r.IsDBNull(6) ? null : (uint)r.GetInt64(6),
                r.IsDBNull(7) ? null : (uint)r.GetInt64(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9)));
        }
        return [.. list];
    }

    public async Task<BotCandidate[]> GetAntiBotScoresAsync(int days = 7, CancellationToken ct = default)
    {
        if (!File.Exists(this.LogDbPath))
            return [];

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long since7d = now - days * 86400L;
        long since24h = now - 86400L;

        var bucketsByChar = new Dictionary<uint, List<(long Bucket, int Kills, int Attacks, int Jumps, int Chats)>>();
        using (var conn = SqliteLogStore.Open(this.LogDbPath, readOnly: true))
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT character_id, bucket_utc, kills, attacks, jumps, chats
                FROM activity_5m
                WHERE bucket_utc >= $since
                ORDER BY character_id, bucket_utc
                """;
            cmd.Parameters.AddWithValue("$since", since7d);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                uint cid = (uint)r.GetInt64(0);
                if (!bucketsByChar.TryGetValue(cid, out var list))
                    bucketsByChar[cid] = list = [];
                list.Add((r.GetInt64(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)));
            }
        }

        if (bucketsByChar.Count == 0)
            return [];

        var ids = bucketsByChar.Keys.ToArray();
        await using var gameDb = new GameDbContext();
        var charInfo = await gameDb.Characters.AsNoTracking()
            .Where(c => ids.Contains(c.CharacterID))
            .Select(c => new { c.CharacterID, c.AccountID, c.Name, c.Level })
            .ToDictionaryAsync(c => c.CharacterID, ct);

        var results = new List<BotCandidate>();
        foreach (var (cid, list) in bucketsByChar)
        {
            int count24 = list.Count(b => b.Bucket >= since24h);
            double hours24 = Math.Round(count24 * 5.0 / 60.0, 1);
            double hours7d = Math.Round(list.Count * 5.0 / 60.0, 1);
            int kills = list.Sum(b => b.Kills);
            int attacks = list.Sum(b => b.Attacks);
            int jumps = list.Sum(b => b.Jumps);
            int chats = list.Sum(b => b.Chats);

            // Longest unbroken streak (adjacent 5-min buckets with at most one 5-min gap)
            int bestStreak = 0, curStreak = 0;
            long prev = -1;
            foreach (var b in list)
            {
                if (prev >= 0 && b.Bucket - prev <= 600)
                    curStreak++;
                else
                    curStreak = 1;
                if (curStreak > bestStreak) bestStreak = curStreak;
                prev = b.Bucket;
            }
            int streakMin = bestStreak * 5;

            int score = 0;
            var flags = new List<string>();
            if (hours24 >= 12) { score += 35; flags.Add($"24s: {hours24:0.0} saat"); }
            else if (hours24 >= 8) { score += 15; flags.Add($"24s: {hours24:0.0} saat"); }

            if (hours7d >= 40) { score += 30; flags.Add($"{days}g: {hours7d:0.0} saat"); }
            if (streakMin >= 180) { score += 35; flags.Add($"Kesintisiz {streakMin / 60.0:0.0} saat"); }
            else if (streakMin >= 120) { score += 15; flags.Add($"Kesintisiz {streakMin / 60.0:0.0} saat"); }

            if (kills >= 10000) { score += 30; flags.Add($"{kills:N0} öldürme"); }
            else if (kills >= 3000) { score += 10; flags.Add($"{kills:N0} öldürme"); }

            if (hours7d >= 3 && kills >= 300 && chats == 0) { score += 20; flags.Add("Sohbetsiz kasma"); }

            charInfo.TryGetValue(cid, out var info);
            results.Add(new BotCandidate(
                cid, info?.AccountID, info?.Name ?? $"#{cid}", info?.Level ?? 0,
                score, hours24, hours7d, streakMin, kills, attacks, jumps, chats, [.. flags]));
        }

        return results.OrderByDescending(x => x.Score).ThenByDescending(x => x.Hours7d).ToArray();
    }

    public async Task<string> ExportCharacterForLlmAsync(uint characterId, int days = 7, CancellationToken ct = default)
    {
        var scores = await this.GetAntiBotScoresAsync(days, ct);
        var summary = scores.FirstOrDefault(s => s.CharacterId == characterId);
        var recentLogs = this.QueryLogs(null, null, null, null, characterId, null, 100);

        var timeline = new List<object>();
        if (File.Exists(this.LogDbPath))
        {
            long since = DateTimeOffset.UtcNow.AddDays(-days).ToUnixTimeSeconds();
            using var conn = SqliteLogStore.Open(this.LogDbPath, readOnly: true);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT bucket_utc, map_id, kills, attacks, jumps, chats, silver_gained, items_looted
                FROM activity_5m
                WHERE character_id = $c AND bucket_utc >= $since
                ORDER BY bucket_utc
                """;
            cmd.Parameters.AddWithValue("$c", (long)characterId);
            cmd.Parameters.AddWithValue("$since", since);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                timeline.Add(new
                {
                    utc = DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)).UtcDateTime.ToString("yyyy-MM-dd HH:mm"),
                    map = r.GetInt64(1),
                    kills = r.GetInt32(2),
                    attacks = r.GetInt32(3),
                    jumps = r.GetInt32(4),
                    chats = r.GetInt32(5),
                    silver = r.GetInt64(6),
                    loot = r.GetInt32(7),
                });
            }
        }

        return JsonSerializer.Serialize(new
        {
            generatedUtc = DateTime.UtcNow,
            windowDays = days,
            context = new
            {
                game = "Fetih Online (Conquer Online 5619 MMORPG)",
                bucketIntervalMinutes = 5,
                explanation = "Each entry in activityBuckets5m represents one 5-minute window where the character was actively performing actions (killing, attacking, jumping, chatting). Gaps between buckets mean the player was idle or offline. Look for inhuman unbroken streaks without breaks, extreme daily/weekly online hours, thousands of kills with zero chat, or flat robotic pacing.",
            },
            player = summary == null ? null : new
            {
                characterId = summary.CharacterId,
                accountId = summary.AccountId,
                characterName = summary.Name,
                level = summary.Level,
                heuristicSuspicionScore = summary.Score,
                activeHoursLast24h = summary.Hours24h,
                activeHoursInWindow = summary.Hours7d,
                longestUnbrokenSessionMinutes = summary.LongestStreakMinutes,
                killsInWindow = summary.Kills7d,
                attacksInWindow = summary.Attacks7d,
                jumpsInWindow = summary.Jumps7d,
                chatMessagesInWindow = summary.Chats7d,
                heuristicFlags = summary.Flags,
            },
            activityBuckets5m = timeline,
            recentEvents = recentLogs.Select(l => new
            {
                utc = l.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"),
                eventName = l.Event,
                message = l.Message,
            }),
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string ClassLineName(byte cls) => (cls >= 100 ? 10 : cls / 10) switch
    {
        1 => "Truva",
        2 => "Savaşçı",
        4 => "Okçu",
        5 => "Ninja",
        6 => "Keşiş",
        7 => "Korsan",
        10 => "Taoist",
        _ => "Diğer",
    };
}
