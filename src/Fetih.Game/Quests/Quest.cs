namespace Fetih.Game.Quests;

using System.Text.Json.Serialization;

// One quest from data/quests/*.json (docs/design/quests.md). Step n (from 1) keeps its
// progress in counter n: a talk step is 0 or 1, a kill step counts up to its count.
public sealed record Quest
{
    [JsonPropertyName("id")] public uint ID { get; init; }
    [JsonPropertyName("chapter")] public string Chapter { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; }
    [JsonPropertyName("level")] public byte Level { get; init; }
    [JsonPropertyName("levels")] public List<byte> Levels { get; init; }
    [JsonPropertyName("after")] public List<uint> After { get; init; } = new();
    [JsonPropertyName("classes")] public List<ushort> Classes { get; init; } = new();
    [JsonPropertyName("giver")] public uint Giver { get; init; }
    [JsonPropertyName("finisher")] public uint Finisher { get; init; }
    [JsonPropertyName("summary")] public string Summary { get; init; }
    [JsonPropertyName("text")] public string Text { get; init; }
    [JsonPropertyName("steps")] public List<QuestStep> Steps { get; init; } = new();
    [JsonPropertyName("reward")] public QuestReward Reward { get; init; } = new();

    public byte MinLevel => this.Levels[0];
    public byte MaxLevel => this.Levels[1];

    public int Target(int index) => this.Steps[index - 1].Kill?.Count ?? 1;

    public bool IsMet(DbTask row) =>
        Enumerable.Range(1, this.Steps.Count).All(i => row.Counter(i) >= this.Target(i));
}

public sealed record QuestStep
{
    [JsonPropertyName("talk")] public uint? Talk { get; init; }
    [JsonPropertyName("kill")] public KillStep Kill { get; init; }
    [JsonPropertyName("collect")] public System.Text.Json.JsonElement? Collect { get; init; }
    [JsonPropertyName("reach")] public System.Text.Json.JsonElement? Reach { get; init; }
    [JsonPropertyName("handler")] public string Handler { get; init; }
}

public sealed record KillStep
{
    [JsonPropertyName("monsters")] public List<uint> Monsters { get; init; } = new();
    // 0: any map
    [JsonPropertyName("map")] public uint Map { get; init; }
    [JsonPropertyName("count")] public int Count { get; init; }
}

public sealed record QuestReward
{
    [JsonPropertyName("share")] public double Share { get; init; }
    [JsonPropertyName("items")] public List<uint> Items { get; init; } = new();
    [JsonPropertyName("silver")] public uint Silver { get; init; }
}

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

    // Every data/quests/*.json, each {"quests": [...]}, in file name order
    public static List<Quest> Load(string directory)
    {
        var quests = new List<Quest>();
        if (!Directory.Exists(directory))
            return quests;
        foreach (var path in Directory.GetFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            var file = DataFiles.Read<QuestFile>(path).Quests ?? new List<Quest>();
            foreach (var quest in file)
            {
                string problem = Problem(quest);
                if (problem != null)
                    throw new InvalidDataException($"{path}: quest {quest.ID}: {problem}");
            }
            quests.AddRange(file);
        }
        var repeated = quests.GroupBy(q => q.ID).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repeated.Count > 0)
            throw new InvalidDataException($"Quest IDs listed more than once: {string.Join(", ", repeated)}");
        return quests;
    }

    // Only what the engine needs to run; the validator checks the rest
    private static string Problem(Quest quest)
    {
        if (quest.ID == 0 || string.IsNullOrEmpty(quest.Name))
            return "no id or name";
        if (quest.Levels is not { Count: 2 } || quest.MinLevel > quest.MaxLevel)
            return "levels must be [min, max]";
        if (quest.Giver == 0 || quest.Finisher == 0)
            return "no giver or finisher";
        if (quest.Steps.Count is 0 or > DbTask.Counters)
            return $"needs 1 to {DbTask.Counters} steps";
        foreach (var step in quest.Steps)
        {
            if (step.Collect != null || step.Reach != null || step.Handler != null)
                return "collect, reach and handler steps aren't played yet";
            if ((step.Talk != null) == (step.Kill != null))
                return "each step is one talk or one kill";
            if (step.Kill is { } kill && (kill.Monsters.Count == 0 || kill.Count <= 0))
                return "a kill needs monsters and a count";
        }
        return quest.Reward.Share < 0 ? "negative share" : null;
    }
}
