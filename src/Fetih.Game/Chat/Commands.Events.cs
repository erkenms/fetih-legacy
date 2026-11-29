namespace Fetih.Game.Chat;

using Fetih.Network.Sockets;

public static partial class Commands
{
    private static async Task<bool> GuildWarAsync(Client client, string[] args, string rest)
    {
        if (args.Length != 1)
            return await UsageAsync(client, "/guildwar <start|end|status>");
        switch (args[0].ToLowerInvariant())
        {
            case "start":
                if (await Social.GuildWar.StartAsync(DateTime.UtcNow, manual: true))
                    await Talk.NoticeAsync(client, "Guild War started.");
                else
                    await Talk.NoticeAsync(client, "Guild War is already running.");
                return true;
            case "end":
                if (await Social.GuildWar.EndAsync(DateTime.UtcNow, manual: true))
                    await Talk.NoticeAsync(client, $"Guild War ended. Winner: {Social.GuildWar.WinnerGuildName ?? "none"}.");
                else
                    await Talk.NoticeAsync(client, "Guild War is not running.");
                return true;
            case "status":
                await Talk.NoticeAsync(client,
                    $"Guild War active={Social.GuildWar.Active}, holder={Social.GuildWar.HolderGuildName ?? "none"}, " +
                    $"winner={Social.GuildWar.WinnerGuildName ?? "none"}, claimed={Social.GuildWar.RewardClaimed}, " +
                    $"schedule={Social.GuildWar.ScheduleText}.");
                return true;
            default:
                return await UsageAsync(client, "/guildwar <start|end|status>");
        }
    }

    private static async Task<bool> BossAsync(Client client, string[] args, string rest)
    {
        if (args.Length == 0)
            return await UsageAsync(client, "/boss <list|spawn <id>>");
        switch (args[0].ToLowerInvariant())
        {
            case "list":
                if (Kernel.Bosses.Count == 0)
                {
                    await Talk.NoticeAsync(client, "No scheduled bosses.");
                    return true;
                }
                foreach (var line in Lines("Bosses:", Kernel.Bosses.All.Select(b =>
                    $"{b.Config.ID} ({b.Monster.Type.Name} @ {b.Config.MapID}:{b.Config.X},{b.Config.Y}, " +
                    $"{(b.Monster.Alive ? "alive" : "dead")})")))
                    await Talk.NoticeAsync(client, line);
                return true;
            case "spawn":
                if (args.Length != 2)
                    return await UsageAsync(client, "/boss <list|spawn <id>>");
                var done = new TaskCompletionSource<BossSpawnResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                MonsterAI.Post(async () =>
                {
                    try { done.TrySetResult(await Kernel.Bosses.SpawnAsync(args[1], DateTime.UtcNow, Random.Shared)); }
                    catch (Exception e) { done.TrySetException(e); }
                });
                var result = await done.Task;
                switch (result)
                {
                    case BossSpawnResult.Spawned:
                        await Talk.NoticeAsync(client, $"Spawned boss {args[1]}.");
                        return true;
                    case BossSpawnResult.AlreadyAlive:
                        await Talk.NoticeAsync(client, $"Boss {args[1]} is already alive.");
                        return false;
                    case BossSpawnResult.NotFound:
                        await Talk.NoticeAsync(client, $"Unknown boss {args[1]}. Try /boss list.");
                        return false;
                    default:
                        await Talk.NoticeAsync(client, $"Could not place boss {args[1]}: no walkable cell.");
                        return false;
                }
            default:
                return await UsageAsync(client, "/boss <list|spawn <id>>");
        }
    }

    private static async Task<bool> StudyAsync(Client client, string[] args, string rest)
    {
        if (args.Length != 1 || !ulong.TryParse(args[0], out ulong amount) || amount == 0)
            return await UsageAsync(client, "/study <amount>");
        await SubClasses.AwardStudyPointsAsync(client, amount);
        await Talk.NoticeAsync(client, $"Study points: {client.Character.StudyPoints}.");
        return true;
    }

    private static async Task<bool> MoveAsync(Client client, uint map, ushort x, ushort y)
    {
        if (await Movement.TeleportAsync(client, map, x, y))
            return true;
        await Talk.NoticeAsync(client, $"Can't teleport to map {map} at {x},{y}.");
        return false;
    }

    public static IEnumerable<string> Lines(string title, IEnumerable<string> items)
    {
        var line = new StringBuilder(title);
        bool first = true;
        foreach (var item in items)
        {
            if (line.Length > 0 && line.Length + item.Length + 2 > LineLength)
            {
                yield return line.ToString();
                line.Clear();
                first = true;
            }
            line.Append(line.Length == 0 ? "" : first ? " " : ", ").Append(item);
            first = false;
        }
        yield return line.ToString();
    }
}
