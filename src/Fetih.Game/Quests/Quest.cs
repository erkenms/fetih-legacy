namespace Fetih.Game.Quests;

using System.Text.Json.Serialization;

// One quest from data/quests/*.json (docs/design/quests.md). Step n (from 1) keeps its
// progress in counter n: talk and reach steps are 0 or 1, a kill step counts up to its
// count. A collect step is counted from the inventory, like the client's [chk_item].
public sealed record Quest
{
    public const string MainLine = "main", SideLine = "side";

    [JsonPropertyName("id")] public uint ID { get; init; }
    [JsonPropertyName("chapter")] public string Chapter { get; init; }
    [JsonPropertyName("line")] public string Line { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; }
    [JsonPropertyName("level")] public byte Level { get; init; }
    [JsonPropertyName("levels")] public List<byte> Levels { get; init; }
    [JsonPropertyName("after")] public List<uint> After { get; init; } = new();
    [JsonPropertyName("classes")] public List<ushort> Classes { get; init; } = new();
    [JsonPropertyName("giver")] public uint Giver { get; init; }
    [JsonPropertyName("finisher")] public uint Finisher { get; init; }
    [JsonPropertyName("summary")] public string Summary { get; init; }
    [JsonPropertyName("text")] public string Text { get; init; }
    // The giver's one line on accepting, giver's or finisher's while open, finisher's on turn-in
    [JsonPropertyName("accept")] public string Accept { get; init; }
    [JsonPropertyName("progress")] public string Progress { get; init; }
    [JsonPropertyName("done")] public string Done { get; init; }
    [JsonPropertyName("steps")] public List<QuestStep> Steps { get; init; } = new();
    [JsonPropertyName("reward")] public QuestReward Reward { get; init; } = new();

    public byte MinLevel => this.Levels[0];
    public byte MaxLevel => this.Levels[1];

    public int Target(int index) => this.Steps[index - 1] switch
    {
        { Kill: { } kill } => kill.Count,
        { Collect: { } collect } => collect.Count,
        _ => 1,
    };

    // held: how many of an item type the player carries
    public bool IsMet(DbTask row, Func<uint, int> held) =>
        Enumerable.Range(1, this.Steps.Count).All(i => this.Steps[i - 1].Collect is { } collect
            ? held(collect.Item) >= collect.Count
            : row.Counter(i) >= this.Target(i));
}

public sealed record QuestStep
{
    [JsonPropertyName("talk")] public uint? Talk { get; init; }
    // What the talk step's NPC says when it's done
    [JsonPropertyName("say")] public string Say { get; init; }
    [JsonPropertyName("kill")] public KillStep Kill { get; init; }
    [JsonPropertyName("collect")] public CollectStep Collect { get; init; }
    [JsonPropertyName("reach")] public ReachStep Reach { get; init; }
    [JsonPropertyName("handler")] public string Handler { get; init; }
}

public sealed record KillStep
{
    [JsonPropertyName("monsters")] public List<uint> Monsters { get; init; } = new();
    // 0: any map
    [JsonPropertyName("map")] public uint Map { get; init; }
    [JsonPropertyName("count")] public int Count { get; init; }
}

// An item that drops from the monsters only while the quest is accepted
public sealed record CollectStep
{
    [JsonPropertyName("item")] public uint Item { get; init; }
    // The quest window's name for it; the item type's own name when empty
    [JsonPropertyName("name")] public string Name { get; init; }
    [JsonPropertyName("count")] public int Count { get; init; }
    [JsonPropertyName("from")] public List<uint> From { get; init; } = new();
    // 0: any map
    [JsonPropertyName("map")] public uint Map { get; init; }
    // Percent per kill
    [JsonPropertyName("chance")] public double Chance { get; init; }
}

// Done within range cells of the point
public sealed record ReachStep
{
    public const int DefaultRange = 3;

    [JsonPropertyName("map")] public uint Map { get; init; }
    [JsonPropertyName("x")] public ushort X { get; init; }
    [JsonPropertyName("y")] public ushort Y { get; init; }
    // The quest window's name for the place
    [JsonPropertyName("name")] public string Name { get; init; }
    [JsonPropertyName("range")] public int Range { get; init; } = DefaultRange;
    // Optional atmospheric line shown when the player arrives
    [JsonPropertyName("note")] public string Note { get; init; }

    public bool At(uint map, int x, int y) =>
        map == this.Map && Math.Max(Math.Abs(x - this.X), Math.Abs(y - this.Y)) <= this.Range;
}

public sealed record QuestReward
{
    [JsonPropertyName("share")] public double Share { get; init; }
    [JsonPropertyName("items")] public List<uint> Items { get; init; } = new();
    [JsonPropertyName("silver")] public uint Silver { get; init; }
}

// What quests refer to, for checking them at load
public sealed record QuestWorld(
    Func<uint, bool> Npc, Func<uint, bool> Monster, Func<uint, bool> Map, Func<uint, bool> Item);

public sealed class QuestTable
{
    private sealed record QuestFile(List<Quest> Quests);

    private readonly Dictionary<uint, Quest> ByID;

    public QuestTable(IEnumerable<Quest> quests)
    {
        this.ByID = quests.ToDictionary(q => q.ID);
        this.All = this.ByID.Values.OrderBy(q => q.ID).ToList();
    }

    public IReadOnlyList<Quest> All { get; }

    public int Count => this.ByID.Count;

    public Quest Find(uint id) => this.ByID.TryGetValue(id, out var q) ? q : null;

    // The reference for every field, checked like the rest but never played
    public const string Sample = "sample.json";

    // Every data/quests/*.json, each {"quests": [...]}, in file name order. With a world,
    // every NPC, monster, map and item a quest names must be in it.
    public static List<Quest> Load(string directory, QuestWorld world = null)
    {
        var all = new List<Quest>();
        var played = new List<Quest>();
        if (!Directory.Exists(directory))
            return played;
        foreach (var path in Directory.GetFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            var file = DataFiles.Read<QuestFile>(path).Quests ?? new List<Quest>();
            foreach (var quest in file)
            {
                string problem = Problem(quest) ?? (world == null ? null : Missing(quest, world));
                if (problem != null)
                    throw new InvalidDataException($"{Path.GetFileName(path)}: quest {quest.ID}: {problem}");
            }
            all.AddRange(file);
            if (Path.GetFileName(path) != Sample)
                played.AddRange(file);
        }
        var repeated = all.GroupBy(q => q.ID).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repeated.Count > 0)
            throw new InvalidDataException($"Quest IDs listed more than once: {string.Join(", ", repeated)}");
        var ids = all.Select(q => q.ID).ToHashSet();
        foreach (var quest in all)
            if (quest.After.FirstOrDefault(a => !ids.Contains(a)) is var a && a != 0)
                throw new InvalidDataException($"quest {quest.ID}: \"after\" names quest {a}, which doesn't exist");
        return played;
    }

    // Only what the engine needs to run; the validator checks the rest
    private static string Problem(Quest quest)
    {
        if (quest.ID == 0 || string.IsNullOrEmpty(quest.Name))
            return "no id or name";
        if (quest.Line is not (Quest.MainLine or Quest.SideLine))
            return $"\"line\" must be \"{Quest.MainLine}\" or \"{Quest.SideLine}\"";
        if (quest.Levels is not { Count: 2 } || quest.MinLevel > quest.MaxLevel)
            return "levels must be [min, max]";
        if (quest.Giver == 0 || quest.Finisher == 0)
            return "no giver or finisher";
        if (string.IsNullOrWhiteSpace(quest.Text) || string.IsNullOrWhiteSpace(quest.Accept) ||
            string.IsNullOrWhiteSpace(quest.Progress) || string.IsNullOrWhiteSpace(quest.Done))
            return "needs text, accept, progress and done";
        if (quest.Steps.Count is 0 or > DbTask.Counters)
            return $"needs 1 to {DbTask.Counters} steps";
        foreach (var step in quest.Steps)
        {
            int kinds = (step.Talk != null ? 1 : 0) + (step.Kill != null ? 1 : 0) +
                (step.Collect != null ? 1 : 0) + (step.Reach != null ? 1 : 0) + (step.Handler != null ? 1 : 0);
            if (kinds != 1)
                return "each step is one talk, kill, collect or reach";
            if (step.Handler != null)
                return "handler steps aren't played yet";
            if (step.Say != null && step.Talk == null)
                return "\"say\" goes with a talk step";
            if (step.Talk is { } talk && talk != quest.Finisher && string.IsNullOrWhiteSpace(step.Say))
                return $"the talk step to {talk} needs \"say\", what that NPC tells the player";
            if (step.Kill is { } kill && (kill.Monsters.Count == 0 || kill.Count <= 0))
                return "a kill needs monsters and a count";
            if (step.Collect is { } collect && (collect.Item == 0 || collect.Count <= 0 || collect.From.Count == 0 ||
                collect.Chance is <= 0 or > 100))
                return "a collect needs an item, a count, monsters to drop it (from) and a chance of 1-100";
            if (step.Reach is { } reach && (reach.Map == 0 || reach.Range < 0))
                return "a reach needs a map, x and y";
        }
        return quest.Reward.Share < 0 ? "negative share" : null;
    }

    private static string Missing(Quest quest, QuestWorld world)
    {
        var npcs = new[] { quest.Giver, quest.Finisher }.Concat(quest.Steps.Where(s => s.Talk != null).Select(s => s.Talk.Value));
        if (npcs.FirstOrDefault(n => !world.Npc(n)) is var npc && npc != 0)
            return $"no NPC {npc} in npcs.json or characters.json";
        var monsters = quest.Steps.SelectMany(s => s.Kill?.Monsters ?? s.Collect?.From ?? new List<uint>());
        if (monsters.FirstOrDefault(m => !world.Monster(m)) is var monster && monster != 0)
            return $"no monster {monster} in monsters.json";
        var maps = quest.Steps.Select(s => s.Kill?.Map ?? s.Collect?.Map ?? s.Reach?.Map ?? 0).Where(m => m != 0);
        if (maps.FirstOrDefault(m => !world.Map(m)) is var map && map != 0)
            return $"no map {map}";
        var items = quest.Steps.Where(s => s.Collect != null).Select(s => s.Collect.Item).Concat(quest.Reward.Items);
        if (items.FirstOrDefault(i => !world.Item(i)) is var item && item != 0)
            return $"no item {item} in itemtype.dat";
        return null;
    }
}
