namespace Fetih.Game.Quests;

// Every line the quest engine and NPC conversations say on their own, in one place. Quest
// and character text comes from data; these fill the gaps around it.
public static class Lines
{
    // NPC dialog
    public const string Greeting = "Merhaba, yolcu.";
    public const string TalkDone = "Haberini aldım, sağ ol.";
    public const string Accept = "Yaparım.";
    public const string NotNow = "Şimdi olmaz.";
    public const string Accepted = "Anlaştık. Ayrıntılar görev penceresinde.";
    public const string Progress = "Daha bitmedi. Görev penceresine bir bak.";
    public const string Done = "Eline sağlık.";
    public const string Back = "Başka bir şey soracağım.";
    public const string Goodbye = "Hoşça kal.";
    public const string Shop = "Neler satıyorsun?";
    public const string Storage = "Eşyalarıma bakayım.";
    public const string Service = "Başka bir işim var.";
    public const string Nothing = "Şu an sana söyleyecek bir şeyim yok.";
    public const string ISee = "Anladım.";

    public static string Offered(Quest q) => q.Name;
    public static string Ready(Quest q) => $"{q.Name} (bitti)";
    public static string Open(Quest q) => $"{q.Name} (sürüyor)";

    // Notices
    public const string CannotTake = "Bu görev alınamaz.";
    public const string Taken = "Bu görevi zaten aldın.";
    public const string WrongClass = "Bu görev senin sınıfına göre değil.";
    public const string NotReady = "Bu görev için henüz hazır değilsin.";
    public static string WrongLevel(Quest q) => $"Bu görev {q.MinLevel}-{q.MaxLevel}. seviyeler için.";
    public static string MakeRoom(int items) => $"Önce çantanda {items} yer aç.";
    public static string Reached(Quest q) => $"{q.Name}: hedefe vardın.";

    // Questinfo.ini: tabs, objectives and the prize line
    public const string MainTab = "Ana Hikâye";
    public const string SideTab = "Yan Görevler";
    public const string TalkTo = "Konuş:";
    public const string Slay = "Yen:";
    public const string Collect = "Topla:";
    public const string Reach = "Git:";
    public const string Experience = "Tecrübe:";
    public const string Silver = "Gümüş:";
}
