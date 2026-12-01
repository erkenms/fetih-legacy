namespace Fetih.Game.Quests;

// Every fixed line of the quest engine, in one place: dialog options, notices and the quest
// window's labels. What NPCs say comes from characters.json and the quests.
public static class Lines
{
    // The player's options in NPC dialogs; what NPCs say is all in data. One variant is
    // picked at random where several read naturally.
    public static readonly string[] Accept = { "Görevi kabul et.", "Tamam, yaparım.", "Olur, hallederim." };
    public static readonly string[] Later = { "Sonra.", "Şimdi olmaz." };
    public static readonly string[] Back = { "Bir şey daha soracağım.", "Başka bir şey var." };
    public static readonly string[] Goodbye = { "Hoşça kal.", "Görüşürüz.", "Kolay gelsin." };
    public static readonly string[] OnMyWay = { "Yola çıkayım.", "Tamam, gidiyorum.", "Hemen bakıyorum." };
    public const string Shop = "Neler satıyorsun?";
    public const string Storage = "Eşyalarıma bakayım.";
    public const string Service = "Başka bir işim var.";

    public static string Offered(Quest q) => q.Name;
    public static string Ready(Quest q) => $"{q.Name} (teslim et)";
    public static string Open(Quest q) => $"{q.Name} (sürüyor)";

    public static string Pick(string[] variants) => variants[Random.Shared.Next(variants.Length)];
    public static string Pick(List<string> variants) => variants[Random.Shared.Next(variants.Count)];

    // NPCs outside characters.json that have nothing else (npcs.json's leftovers)
    public const string Nothing = "Şu an sana söyleyecek bir şeyim yok.";
    public const string ISee = "Anladım.";

    // Notices
    public const string CannotTake = "Bu görev alınamaz.";
    public const string Taken = "Bu görevi zaten aldın.";
    public const string WrongClass = "Bu görev senin sınıfına göre değil.";
    public const string NotReady = "Bu görev için henüz hazır değilsin.";
    public static string WrongLevel(Quest q) => $"Bu görev {q.MinLevel}-{q.MaxLevel}. seviyeler için.";
    public static string MakeRoom(int items) => $"Önce çantanda {items} yer aç.";
    public static string Reached(Quest q) => $"{q.Name}: hedefe vardın.";
    public static string KillProgress(string monster, int have, int need) => $"{monster}: {have}/{need}";
    public static string Collected(string item, int have, int need) => $"{item} alındı ({have}/{need})";
    public static string BagFullDropped(string item) => $"Çantan dolu — {item} yere düştü.";
    public static string QuestReady(Quest q, string finisher) =>
        string.IsNullOrEmpty(finisher) ? $"{q.Name} tamamlandı!" : $"{q.Name} tamamlandı! {finisher} ile konuş.";
    public static string Rewarded(Quest q, uint silver, IReadOnlyList<string> items)
    {
        var parts = new List<string>();
        if (q.Reward.Share > 0)
            parts.Add($"%{Math.Round(q.Reward.Share * 100)} tecrübe");
        if (silver > 0)
            parts.Add($"{silver:N0} gümüş");
        if (items.Count > 0)
            parts.Add(string.Join(", ", items));
        return parts.Count == 0 ? $"{q.Name} tamamlandı." : $"{q.Name} ödülü: {string.Join(" · ", parts)}";
    }

    // Questinfo.ini: tabs, objectives and the prize line
    public const string MainTab = "Ana Hikâye";
    public const string SideTab = "Yan Görevler";
    public const string TalkTo = "Konuş:";
    public const string Slay = "Avla:";
    public const string Collect = "Topla:";
    public const string Reach = "Git:";
    public const string Experience = "Tecrübe:";
    public const string Silver = "Gümüş:";
}
