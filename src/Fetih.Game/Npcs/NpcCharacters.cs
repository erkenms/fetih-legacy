namespace Fetih.Game.Npcs;

using System.Text.Json.Serialization;

// A character from data/characters.json: an NPC with our name, greetings by situation,
// small talk and the quests it gives or finishes. Its look copies one of the client's (npc.ini
// NpcType<look>) under our name: the client build adds those copies, the server shows them.
public sealed record NpcCharacter
{
    // npc.ini's own looks end at 1914; ours start here, one per character in ID order
    public const ushort FirstLook = 2000;
    public const int MaxName = 15;

    [JsonPropertyName("id")] public uint NpcID { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; }
    [JsonPropertyName("look")] public ushort Look { get; init; }
    [JsonPropertyName("map")] public uint MapID { get; init; }
    [JsonPropertyName("x")] public ushort X { get; init; }
    [JsonPropertyName("y")] public ushort Y { get; init; }
    // The lookface's last digit
    [JsonPropertyName("facing")] public byte Facing { get; init; }
    // 2 talks; 3 opens the warehouse, like npcs.json
    [JsonPropertyName("role")] public byte Role { get; init; } = 2;
    // The dialog's portrait
    [JsonPropertyName("face")] public byte Face { get; init; }
    [JsonPropertyName("greetings")] public Greetings Greetings { get; init; } = new();
    [JsonPropertyName("talk")] public List<SmallTalk> Talk { get; init; } = new();
}

// What the character says on opening its dialog, by situation; one line picked at random
public sealed record Greetings
{
    // The player's first time
    [JsonPropertyName("first")] public List<string> First { get; init; } = new();
    // It has a quest the player can take
    [JsonPropertyName("offer")] public List<string> Offer { get; init; } = new();
    // A quest it gave or finishes is open (or ready to turn in)
    [JsonPropertyName("open")] public List<string> Open { get; init; } = new();
    // Nothing to give: its quests are done, or none fit yet
    [JsonPropertyName("idle")] public List<string> Idle { get; init; } = new();
}

// A question the player can ask, shown after quest "after" is done and until quest
// "until" is (0: always)
public sealed record SmallTalk
{
    [JsonPropertyName("ask")] public string Ask { get; init; }
    [JsonPropertyName("answer")] public string Answer { get; init; }
    [JsonPropertyName("after")] public uint After { get; init; }
    [JsonPropertyName("until")] public uint Until { get; init; }
}

public sealed class NpcCharacters
{
    private sealed record CharacterFile(List<NpcCharacter> Characters);

    private readonly Dictionary<uint, NpcCharacter> ByNpc;
    private readonly Dictionary<uint, ushort> Looks;

    public NpcCharacters(IEnumerable<NpcCharacter> characters)
    {
        this.ByNpc = characters.ToDictionary(c => c.NpcID);
        this.Looks = this.ByNpc.Keys.Order()
            .Select((id, i) => (id, look: (ushort)(NpcCharacter.FirstLook + i)))
            .ToDictionary(x => x.id, x => x.look);
    }

    public IEnumerable<NpcCharacter> All => this.ByNpc.Values.OrderBy(c => c.NpcID);

    public int Count => this.ByNpc.Count;

    public NpcCharacter Find(uint npcID) => this.ByNpc.TryGetValue(npcID, out var c) ? c : null;

    // The npc.ini NpcType the client build adds for the character
    public ushort LookOf(NpcCharacter character) => this.Looks[character.NpcID];

    public Npc ToNpc(NpcCharacter c) => new Npc
    {
        NpcID = c.NpcID,
        Lookface = (ushort)(this.LookOf(c) * 10 + c.Facing),
        Role = c.Role,
        MapID = c.MapID,
        X = c.X,
        Y = c.Y,
    };

    public static List<NpcCharacter> Load(string path)
    {
        if (!File.Exists(path))
            return new List<NpcCharacter>();
        var characters = DataFiles.Read<CharacterFile>(path).Characters ?? new List<NpcCharacter>();
        var repeated = characters.GroupBy(c => c.NpcID).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repeated.Count > 0)
            throw new InvalidDataException($"{path} lists these NPC IDs more than once: {string.Join(", ", repeated)}");
        foreach (var c in characters)
        {
            string problem =
                c.NpcID == 0 ? "no id" :
                string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > NpcCharacter.MaxName ? $"a name of 1 to {NpcCharacter.MaxName} letters" :
                c.Name.Contains(',') || c.Name.Contains(']') ? "no comma or ] in the name" :
                c.Look == 0 || c.MapID == 0 ? "a look and a map" :
                c.Facing > 9 ? "facing 0-9" :
                Empty(c.Greetings.First) ? "greetings.first" :
                Empty(c.Greetings.Idle) ? "greetings.idle" :
                c.Talk.Any(t => string.IsNullOrWhiteSpace(t.Ask) || string.IsNullOrWhiteSpace(t.Answer)) ? "an ask and an answer in each talk" :
                null;
            if (problem != null)
                throw new InvalidDataException($"{Path.GetFileName(path)}: character {c.NpcID}: needs {problem}");
        }
        if (characters.Count > ushort.MaxValue / 10 - NpcCharacter.FirstLook)
            throw new InvalidDataException($"{path}: too many characters for the client's looks");
        return characters;
    }

    private static bool Empty(List<string> lines) => lines == null || lines.Count == 0 || lines.Any(string.IsNullOrWhiteSpace);

    // Every NPC a quest names is a character with lines for each situation it can be in,
    // and small talk names quests that exist
    public void Check(IReadOnlyCollection<Quests.Quest> quests)
    {
        foreach (var q in quests)
        {
            var named = new[] { q.Giver, q.Finisher }.Concat(q.Steps.Where(s => s.Talk != null).Select(s => s.Talk.Value));
            if (named.FirstOrDefault(id => this.Find(id) == null) is var id && id != 0)
                throw new InvalidDataException($"quest {q.ID}: NPC {id} isn't in characters.json, so it has nothing to say");
            if (Empty(this.Find(q.Giver).Greetings.Offer))
                throw new InvalidDataException($"characters.json: character {q.Giver} gives quest {q.ID} but has no greetings.offer");
            foreach (var npc in new[] { q.Giver, q.Finisher }.Where(n => Empty(this.Find(n).Greetings.Open)))
                throw new InvalidDataException($"characters.json: character {npc} gives or finishes quest {q.ID} but has no greetings.open");
        }
        var ids = quests.Select(q => q.ID).ToHashSet();
        foreach (var c in this.ByNpc.Values)
            foreach (var t in c.Talk)
                foreach (var id in new[] { t.After, t.Until }.Where(id => id != 0 && !ids.Contains(id)))
                    throw new InvalidDataException($"characters.json: character {c.NpcID}: talk names quest {id}, which doesn't exist");
    }
}
