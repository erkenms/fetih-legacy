using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// What the world can be built from, for agents writing content: every map, monster type,
// NPC look and task item the client has, with where our spawns put monsters today. Reads
// the asset build's catalogs, data/spawns.json and the client's ini/npc.ini; writes
// content/toolbox/*.md. Today's NPC placements aren't listed: they aren't binding.
static class ToolboxBuild {
    public static int Run(string assetsDir, string dataDir, string clientDir, string outputDir) {
        JsonArray Catalog(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(assetsDir, name)))!.AsArray();
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        var spawns = JsonNode.Parse(File.ReadAllText(Path.Combine(dataDir, "spawns.json")), null, options)!["spawns"]!.AsArray();
        var monsters = Catalog("monsters.json").Select(m => m!).ToDictionary(m => (int)m["id"]!);
        var maps = Catalog("maps.json").Select(m => m!).ToList();
        var looks = JsonNode.Parse(File.ReadAllText(Path.Combine(assetsDir, "looks.json")))!["npc"]!.AsObject();

        var onMap = spawns.GroupBy(s => (int)s!["map"]!).ToDictionary(g => g.Key,
            g => g.GroupBy(s => (int)s!["monster"]!).Select(m => (Id: m.Key, Count: m.Sum(s => (int)s!["amount"]!))).ToList());
        var mapsOf = onMap.SelectMany(kv => kv.Value.Select(m => (m.Id, Map: kv.Key)))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Map).Distinct()));
        string Name(JsonNode m) => (string?)m["name"] ?? "";
        // Monsters only the client has keep their fields under "client"; their look is their ID
        static int? Int(JsonNode? n) => int.TryParse(n?.ToString(), out var i) ? i : null;
        int Level(int id) => monsters.TryGetValue(id, out var m) ? Int(m["level"]) ?? Int(m["client"]?["Level"]) ?? 0 : 0;
        string Life(JsonNode m) => $"{m["life"] ?? m["client"]?["MaxLife"]}";
        string Look(JsonNode m) => $"{m["lookface"] ?? m["id"]}";
        bool Boss(JsonNode m) => (bool?)m["boss"] ?? Int(m["client"]?["Boss"]) > 0;

        Directory.CreateDirectory(outputDir);
        var md = new StringBuilder("# Maps\n\nEvery client map. Monsters: what data/spawns.json puts there today (type, level, how many).\n\n| Map | Name | Monsters |\n|---|---|---|\n");
        foreach (var map in maps.OrderBy(m => onMap.TryGetValue((int)m["id"]!, out var s) ? s.Min(x => Level(x.Id)) : 999).ThenBy(m => (int)m["id"]!)) {
            var list = onMap.GetValueOrDefault((int)map["id"]!) ?? [];
            md.Append($"| {map["id"]} | {Name(map)} | {string.Join(", ", list.OrderBy(x => Level(x.Id)).Select(x => $"{(monsters.TryGetValue(x.Id, out var m) ? Name(m) : x.Id.ToString())} {Level(x.Id)} ×{x.Count}"))} |\n");
        }
        File.WriteAllText(Path.Combine(outputDir, "maps.md"), md.ToString());

        md = new StringBuilder("# Monsters\n\nEvery monster type (ours and the client's). Look: the model; a new type can reuse any look.\n\n| ID | Name | Level | Life | Look | Boss | Spawned on |\n|---|---|---|---|---|---|---|\n");
        foreach (var m in monsters.Values.OrderBy(m => Level((int)m["id"]!)).ThenBy(m => (int)m["id"]!))
            md.Append($"| {m["id"]} | {Name(m)} | {Level((int)m["id"]!)} | {Life(m)} | {Look(m)} | {(Boss(m) ? "yes" : "")} | {mapsOf.GetValueOrDefault((int)m["id"]!)} |\n");
        File.WriteAllText(Path.Combine(outputDir, "monsters.md"), md.ToString());

        md = new StringBuilder("# NPC looks\n\nEvery NPC look in the client's ini/npc.ini. An NPC's lookface is look × 10 + direction. Picture: rendered in Studio.\n\n| Look | Name | Picture |\n|---|---|---|\n");
        int? type = null;
        foreach (var line in File.ReadLines(Path.Combine(clientDir, "ini", "npc.ini"), Fetih.Network.Packets.ClientText.Encoding)) {
            var t = line.Trim();
            if (t.StartsWith("[NpcType") && int.TryParse(t[8..^1], out var n))
                type = n;
            else if (type is int look && t.StartsWith("Name=")) {
                bool pictured = Enumerable.Range(0, 10).Any(d => looks.ContainsKey((look * 10 + d).ToString()));
                md.Append($"| {look} | {t[5..]} | {(pictured ? "yes" : "")} |\n");
                type = null;
            }
        }
        File.WriteAllText(Path.Combine(outputDir, "npc-looks.md"), md.ToString());

        md = new StringBuilder("# Task items\n\nThe client's 71xxxx items, made for quests: collect, deliver, keys, proofs.\n\n| ID | Name |\n|---|---|\n");
        foreach (var item in Catalog("items.json").Where(i => (int)i!["id"]! is >= 710000 and < 720000))
            md.Append($"| {item!["id"]} | {Name(item)} |\n");
        File.WriteAllText(Path.Combine(outputDir, "items.md"), md.ToString());

        Console.WriteLine($"{outputDir}: {maps.Count} maps, {monsters.Count} monster types, task items, NPC looks");
        return 0;
    }
}
