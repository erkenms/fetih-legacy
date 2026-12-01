namespace Fetih.Game.Quests;

using static Fetih.Game.Packets.MsgTaskStatus;

// The client's quest window shows each quest's status from these values
public enum QuestStatus : ushort
{
    Accepted = 0,
    Completed = 1,
    NotAccepted = 2,
    Failed = 5,
}

// A character's quest rows, and the NPC characters it has spoken to
public sealed class QuestLog
{
    public Dictionary<uint, DbTask> Rows { get; } = new Dictionary<uint, DbTask>();
    public HashSet<uint> Met { get; } = new HashSet<uint>();

    public QuestLog() { }

    public QuestLog(IEnumerable<DbTask> rows, IEnumerable<uint> met)
    {
        foreach (var row in rows)
            this.Rows[row.TaskID] = row;
        this.Met.UnionWith(met);
    }

    public QuestStatus Status(uint id) =>
        this.Rows.TryGetValue(id, out var row) ? (QuestStatus)row.Status : QuestStatus.NotAccepted;

    public IEnumerable<DbTask> Accepted => this.Rows.Values.Where(r => r.Status == (byte)QuestStatus.Accepted);
}

// Plays quests from data: accept, count, complete, abandon, fail. Every quest is one-time.
// Runs on the player's own packet queue.
public static class Questing
{
    public static async Task LoadAsync(Client client) =>
        client.Quests = new QuestLog(await TasksRepository.LoadAsync(client.ID), await TasksRepository.LoadMetAsync(client.ID));

    // True the first time the player speaks to the NPC
    public static async Task<bool> MeetAsync(Client client, uint npcID)
    {
        if (!client.Quests.Met.Add(npcID))
            return false;
        await TasksRepository.SaveMetAsync(client.ID, npcID);
        return true;
    }

    // Seconds left on a timed quest, 0 when untimed or over
    private static int TimeLeft(DbTask row, DateTime now) =>
        row.EndsAt is { } ends && ends > now ? (int)Math.Ceiling((ends - now).TotalSeconds) : 0;

    public static async Task QueryAsync(Client client, IEnumerable<uint> ids)
    {
        var now = DateTime.UtcNow;
        var entries = ids.Select(id => client.Quests.Rows.TryGetValue(id, out var row)
            ? new Entry(id, row.Status, TimeLeft(row, now))
            : new Entry(id, (ushort)QuestStatus.NotAccepted)).ToList();
        for (int at = 0; at < entries.Count; at += MaxEntries)
            await client.SendAsync(new MsgTaskStatus(StatusAction.Query,
                entries.Skip(at).Take(MaxEntries).ToArray()));
    }

    public static Task DetailAsync(Client client, uint id) =>
        client.SendAsync(new MsgTaskDetailInfo(id, client.Quests.Rows.TryGetValue(id, out var row)
            ? row.AllCounters()
            : new int[DbTask.Counters]));

    public static string CannotAccept(Client client, Quest quest)
    {
        if (quest == null)
            return "unknown";
        var character = client.Character;
        if (client.Quests.Status(quest.ID) != QuestStatus.NotAccepted)
            return "taken";
        if (character.Level < quest.MinLevel || character.Level > quest.MaxLevel)
            return "level";
        if (quest.Classes.Count > 0 && !quest.Classes.Contains(character.CurrentClass))
            return "class";
        if (quest.After.Any(id => client.Quests.Status(id) != QuestStatus.Completed))
            return "after";
        return null;
    }

    public static async Task<bool> AcceptAsync(Client client, uint id)
    {
        var quest = Kernel.Quests.Find(id);
        string problem = CannotAccept(client, quest);
        if (problem != null)
        {
            Reject(client, id, "accept", problem);
            await Talk.NoticeAsync(client, problem switch
            {
                "unknown" => Lines.CannotTake,
                "taken" => Lines.Taken,
                "level" => Lines.WrongLevel(quest),
                "class" => Lines.WrongClass,
                _ => Lines.NotReady,
            });
            return false;
        }

        var row = new DbTask
        {
            CharacterID = client.ID,
            TaskID = id,
            Status = (byte)QuestStatus.Accepted,
            AcceptedAt = DateTime.UtcNow,
        };
        // Talking to the finisher is the turn-in itself, so the client's "?" shows over it
        for (int i = 1; i <= quest.Steps.Count; i++)
            if (quest.Steps[i - 1].Talk == quest.Finisher)
                row.SetCounter(i, 1);
        client.Quests.Rows[id] = row;
        await TasksRepository.SaveAsync(row);
        await client.SendAsync(new MsgTaskStatus(StatusAction.Accept, new Entry(id, row.Status)));
        await client.SendAsync(new MsgTaskDetailInfo(id, row.AllCounters()));
        LogEvents.For(typeof(Questing), LogEvents.QuestAccepted).Information(
            "{Name} accepted quest {QuestId} {QuestName}", client.Character.Name, id, quest.Name);
        return true;
    }

    public static async Task<bool> CompleteAsync(Client client, uint id)
    {
        var quest = Kernel.Quests.Find(id);
        if (quest == null || !client.Quests.Rows.TryGetValue(id, out var row) ||
            row.Status != (byte)QuestStatus.Accepted || !IsMet(client, quest, row))
        {
            Reject(client, id, "complete", "not_met");
            return false;
        }
        var items = quest.Reward.Items
            .Select(t => Kernel.ItemTypes.TryGet(t, out var type) ? type : null)
            .Where(t => t != null).ToList();
        if (client.Inventory.FreeSlots < items.Count)
        {
            Reject(client, id, "complete", "inventory_full");
            await Talk.NoticeAsync(client, Lines.MakeRoom(items.Count));
            return false;
        }
        foreach (var collect in quest.Steps.Select(s => s.Collect).Where(c => c != null))
            if (!await ItemActions.TakeAsync(client, collect.Item, collect.Count, "quest"))
            {
                Reject(client, id, "complete", "items_gone");
                return false;
            }

        row.Status = (byte)QuestStatus.Completed;
        row.EndsAt = null;
        await TasksRepository.SaveAsync(row);
        await client.SendAsync(new MsgTaskStatus(StatusAction.Complete, new Entry(id, row.Status)));
        LogEvents.For(typeof(Questing), LogEvents.QuestCompleted).Information(
            "{Name} completed quest {QuestId} {QuestName}", client.Character.Name, id, quest.Name);

        await Progress.AwardExperienceAsync(client, Experience(quest), "quest");
        if (quest.Reward.Silver > 0)
            await Progress.ChangeSilverAsync(client, quest.Reward.Silver, "quest");
        foreach (var type in items)
            await ItemActions.GiveAsync(client, type, "quest");
        await Talk.NoticeAsync(client, Lines.Rewarded(quest, quest.Reward.Silver, items.Select(t => t.Name).ToList()));
        return true;
    }

    // A share of the level the quest is written for, so the curve can change under it
    public static ulong Experience(Quest quest) =>
        Kernel.Experience.TryGetRequired(quest.Level, out var required)
            ? (ulong)Math.Round(required * quest.Reward.Share)
            : 0;

    public static async Task AbandonAsync(Client client, uint id)
    {
        var status = client.Quests.Status(id);
        if (status is not (QuestStatus.Accepted or QuestStatus.Failed))
        {
            Reject(client, id, "abandon", status.ToString());
            return;
        }
        client.Quests.Rows.Remove(id);
        await TasksRepository.DeleteAsync(client.ID, id);
        if (Kernel.Quests.Find(id) is { } quest)
            foreach (var collect in quest.Steps.Select(s => s.Collect).Where(c => c != null))
                if (client.Inventory.CountOf(collect.Item) is > 0 and var held)
                    await ItemActions.TakeAsync(client, collect.Item, held, "quest_abandoned");
        await client.SendAsync(new MsgTaskStatus(StatusAction.GiveUp, new Entry(id, (ushort)QuestStatus.NotAccepted)));
        LogEvents.For(typeof(Questing), LogEvents.QuestAbandoned).Information(
            "{Name} abandoned quest {QuestId}", client.Character.Name, id);
    }

    public static async Task FailAsync(Client client, uint id)
    {
        if (!client.Quests.Rows.TryGetValue(id, out var row) || row.Status != (byte)QuestStatus.Accepted)
            return;
        row.Status = (byte)QuestStatus.Failed;
        await TasksRepository.SaveAsync(row);
        await client.SendAsync(new MsgTaskStatus(StatusAction.Fail, new Entry(id, row.Status)));
        LogEvents.For(typeof(Questing), LogEvents.QuestFailed).Information(
            "{Name} failed quest {QuestId}", client.Character.Name, id);
    }

    // The client's countdown ran out; only the server's clock fails it
    public static Task TimedOutAsync(Client client, uint id)
    {
        if (client.Quests.Rows.TryGetValue(id, out var row) && row.EndsAt is { } ends && ends <= DateTime.UtcNow)
            return FailAsync(client, id);
        Reject(client, id, "time_out", "not_timed_out");
        return Task.CompletedTask;
    }

    public static bool IsMet(Client client, Quest quest, DbTask row) =>
        quest.IsMet(row, client.Inventory.CountOf);

    // Kills count, and quest items collect straight into the bag (ground fallback if full)
    public static async Task OnKillAsync(Client client, Monster monster, ushort x, ushort y)
    {
        uint monsterType = monster.Type.ID, mapID = monster.Map.Id;
        foreach (var row in client.Quests.Accepted.ToList())
        {
            var quest = Kernel.Quests.Find(row.TaskID);
            if (quest == null)
                continue;
            bool wasMet = IsMet(client, quest, row);
            bool changed = false;
            bool collected = false;
            for (int i = 1; i <= quest.Steps.Count; i++)
            {
                var step = quest.Steps[i - 1];
                if (step.Collect is { } collect && collect.From.Contains(monsterType) &&
                    (collect.Map == 0 || collect.Map == mapID) &&
                    client.Inventory.CountOf(collect.Item) < collect.Count &&
                    Random.Shared.NextDouble() * 100 < collect.Chance)
                {
                    if (Kernel.ItemTypes.TryGet(collect.Item, out var itemType))
                    {
                        string label = string.IsNullOrWhiteSpace(collect.Name) ? itemType.Name : collect.Name;
                        if (await ItemActions.GiveAsync(client, itemType, "quest_collect") != null)
                        {
                            collected = true;
                            int held = Math.Min(client.Inventory.CountOf(collect.Item), collect.Count);
                            await Talk.NoticeAsync(client, Lines.Collected(label, held, collect.Count));
                        }
                        else
                        {
                            await Combat.Loot.PlaceItemAsync(client, monster, x, y, collect.Item);
                            await Talk.NoticeAsync(client, Lines.BagFullDropped(label));
                        }
                    }
                }
                var kill = step.Kill;
                if (kill == null || !kill.Monsters.Contains(monsterType) ||
                    (kill.Map != 0 && kill.Map != mapID) || row.Counter(i) >= kill.Count)
                    continue;
                int have = row.Counter(i) + 1;
                row.SetCounter(i, have);
                changed = true;
                if (have == kill.Count || kill.Count <= 10 || have % 5 == 0)
                    await Talk.NoticeAsync(client, Lines.KillProgress(monster.Type.Name, have, kill.Count));
            }
            if (changed)
                await ProgressedAsync(client, quest, row);
            if ((changed || collected) && !wasMet && IsMet(client, quest, row))
                await Talk.NoticeAsync(client, Lines.QuestReady(quest, FinisherName(quest)));
        }
    }

    // Reach steps, after every move
    public static async Task OnMovedAsync(Client client)
    {
        var character = client.Character;
        if (character == null || client.Quests == null)
            return;
        foreach (var row in client.Quests.Accepted.ToList())
        {
            var quest = Kernel.Quests.Find(row.TaskID);
            if (quest == null)
                continue;
            bool wasMet = IsMet(client, quest, row);
            bool changed = false;
            for (int i = 1; i <= quest.Steps.Count; i++)
                if (quest.Steps[i - 1].Reach is { } reach && row.Counter(i) == 0 &&
                    reach.At(character.MapID, character.X, character.Y))
                {
                    row.SetCounter(i, 1);
                    changed = true;
                    await ProgressedAsync(client, quest, row);
                    await Talk.NoticeAsync(client, string.IsNullOrWhiteSpace(reach.Note) ? Lines.Reached(quest) : reach.Note);
                }
            if (changed && !wasMet && IsMet(client, quest, row))
                await Talk.NoticeAsync(client, Lines.QuestReady(quest, FinisherName(quest)));
        }
    }

    private static async Task ProgressedAsync(Client client, Quest quest, DbTask row)
    {
        await TasksRepository.SaveAsync(row);
        await client.SendAsync(new MsgTaskDetailInfo(row.TaskID, row.AllCounters()));
        LogEvents.For(typeof(Questing), LogEvents.QuestProgressed).Debug(
            "{Name} progressed quest {QuestId}: {Counters}", client.Character.Name, quest.ID, row.AllCounters());
    }

    // Done when the NPC is spoken to; the steps that moved
    public static async Task<List<QuestStep>> TalkedToAsync(Client client, uint npcID)
    {
        var done = new List<QuestStep>();
        foreach (var row in client.Quests.Accepted.ToList())
        {
            var quest = Kernel.Quests.Find(row.TaskID);
            if (quest == null)
                continue;
            bool wasMet = IsMet(client, quest, row);
            bool changed = false;
            for (int i = 1; i <= quest.Steps.Count; i++)
                if (quest.Steps[i - 1].Talk == npcID && row.Counter(i) == 0)
                {
                    row.SetCounter(i, 1);
                    done.Add(quest.Steps[i - 1]);
                    changed = true;
                }
            if (changed)
            {
                await ProgressedAsync(client, quest, row);
                if (!wasMet && quest.Finisher != npcID && IsMet(client, quest, row))
                    await Talk.NoticeAsync(client, Lines.QuestReady(quest, FinisherName(quest)));
            }
        }
        return done;
    }

    private static string FinisherName(Quest quest) =>
        Kernel.Characters.Find(quest.Finisher)?.Name;

    private static void Reject(Client client, uint id, string what, string reason) =>
        LogEvents.For(typeof(Questing), LogEvents.QuestRejected).Warning(
            "{Name} couldn't {What} quest {QuestId}: {Reason}", client.Character?.Name, what, id, reason);
}
