namespace Fetih.Game.States;

// A class is a line (tens; every taoist class from 100 is one line) and a rank (ones).
// Each rank up asks for a level, and the last three for an item. Taoists choose water or
// fire when they become rank 2: 101 goes to 132 or 142.
public static class Promotion
{
    public const byte MaxRank = 5;
    public const uint Emerald = 1080001, Meteor = 1088001, MoonBox = 721080;
    public const byte Taoist = 101, WaterTaoist = 132, FireTaoist = 142;

    private static readonly byte[] Levels = { 15, 40, 70, 100, 110 };
    private static readonly uint[] Items = { 0, 0, Emerald, Meteor, MoonBox };

    private static readonly Dictionary<byte, string> Names = new Dictionary<byte, string>
    {
        [10] = "Stajyer Truvan",
        [11] = "Truvan",
        [12] = "Kıdemli Truvan",
        [13] = "Kaplan Truvan",
        [14] = "Ejder Truvan",
        [15] = "Truvan Usta",
        [20] = "Stajyer Savaşçı",
        [21] = "Savaşçı",
        [22] = "Rütbeli Savaşçı",
        [23] = "Gümüş Savaşçı",
        [24] = "Altın Savaşçı",
        [25] = "Savaşçı Usta",
        [40] = "Stajyer Okçu",
        [41] = "Okçu",
        [42] = "Kartal Okçu",
        [43] = "Kaplan Okçu",
        [44] = "Ejder Okçu",
        [45] = "Okçu Usta",
        [50] = "Stajyer Ninja",
        [51] = "Ninja",
        [52] = "Orta Ninja",
        [53] = "Koyu Ninja",
        [54] = "Mistik Ninja",
        [55] = "Ninja Usta",
        [60] = "Stajyer Rahip",
        [61] = "Rahip",
        [62] = "Dayana Rahip",
        [63] = "Erdemli Rahip",
        [64] = "Prajna Rahip",
        [65] = "Nirvana Rahip",
        [70] = "Stajyer Korsan",
        [71] = "Korsan",
        [72] = "Topçu Korsan",
        [73] = "Serdümen",
        [74] = "Korsan Kaptan",
        [75] = "Korsan Lord",
        [100] = "Stajyer Taoist",
        [101] = "Taoist",
        [132] = "Su Taoist",
        [133] = "Su Büyücüsü",
        [134] = "Su Ustası",
        [135] = "Su Azizi",
        [142] = "Ateş Taoist",
        [143] = "Ateş Büyücüsü",
        [144] = "Ateş Ustası",
        [145] = "Ateş Azizi",
    };

    public static int Line(byte currentClass) => currentClass >= 100 ? 10 : currentClass / 10;

    public static int Rank(byte currentClass) => currentClass % 10;

    public static string Name(byte currentClass) =>
        Names.TryGetValue(currentClass, out var name) ? name : $"sınıf {currentClass}";

    public static bool Exists(byte currentClass) => Names.ContainsKey(currentClass);

    public static bool ChoosesElement(byte currentClass) => currentClass == Taoist;

    // The class a promotion leads to; a taoist's second names the element chosen
    public static byte? Next(byte currentClass, byte element = 0)
    {
        if (Rank(currentClass) >= MaxRank || !Exists(currentClass))
            return null;
        if (ChoosesElement(currentClass))
            return element is WaterTaoist or FireTaoist ? element : null;
        return element == 0 ? (byte)(currentClass + 1) : null;
    }

    public static byte RequiredLevel(byte currentClass) => Levels[Rank(currentClass)];

    // The item the next promotion takes, or 0
    public static uint RequiredItem(byte currentClass) => Items[Rank(currentClass)];

    // Why the player can't be promoted to the class, or null
    public static string Unmet(Client client, byte line, byte element)
    {
        var character = client.Character;
        if (Line(character.CurrentClass) != line)
            return "other_line";
        if (Rank(character.CurrentClass) >= MaxRank)
            return "max_rank";
        if (Next(character.CurrentClass, element) == null)
            return "no_choice";
        if (character.Level < RequiredLevel(character.CurrentClass))
            return "level";
        uint item = RequiredItem(character.CurrentClass);
        if (item != 0 && client.Inventory.Items.All(i => i.TypeID != item))
            return "no_item";
        return null;
    }

    // Promotes the player at a master of the line, taking the item it costs; null when done,
    // or why not
    public static async Task<string> PromoteAsync(Client client, byte line, byte element, string npc)
    {
        var character = client.Character;
        if (character == null)
            return "not_found";
        byte from = character.CurrentClass;
        string reason = Unmet(client, line, element);
        uint itemType = reason == null ? RequiredItem(from) : 0;
        var item = itemType == 0 ? null : client.Inventory.Items.FirstOrDefault(i => i.TypeID == itemType);
        if (itemType != 0 && (item == null || !client.Inventory.TakeOne(item)))
            reason = "no_item";
        if (reason != null)
        {
            LogEvents.For(typeof(Promotion), LogEvents.CharacterPromotionRejected).Information(
                "{Name} can't be promoted from class {FromClass} at NPC {Npc}: {Reason}",
                character.Name, from, npc, reason);
            return reason;
        }

        if (item != null)
            await ItemActions.SaveTakenAsync(client, item);

        byte to = Next(from, element).Value;
        await Progress.SetClassAsync(client, to);
        LogEvents.For(typeof(Promotion), LogEvents.CharacterPromoted).Information(
            "{Name} was promoted from class {FromClass} to {Class} at NPC {Npc} for item {ItemTypeId}",
            character.Name, from, to, npc, itemType);
        await client.SaveAsync("promotion");
        return null;
    }
}
