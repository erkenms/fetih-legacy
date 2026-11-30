namespace Fetih.Game.Npcs;

using Fetih.Game.Magic;

// The class masters of the Job Center, each promoting players of its own line and teaching
// them its line's skills
public static class JobCenter
{
    public const uint TrojanStarID = 10022, WarriorGodID = 10001, ArcherGodID = 400, WindSageID = 4972,
        HeadAbbotID = 8314, TaoistMoonID = 10000, PirateLordID = 10070;
    private const byte Promote = 1, Water = 2, Fire = 3, Teach = 4;

    // Option FirstSkill + i learns the i-th skill the master teaches; FirstPage + n lists
    // the n-th page of them
    private const byte FirstSkill = 10, FirstPage = 100;

    // As many skills as a page of the dialog lists
    private const int SkillsPerPage = 6;

    private sealed record Master(byte Line, string Class);

    private static readonly Dictionary<uint, Master> Masters = new Dictionary<uint, Master>
    {
        [TrojanStarID] = new Master(1, "Truvan"),
        [WarriorGodID] = new Master(2, "Savaşçı"),
        [ArcherGodID] = new Master(4, "Okçu"),
        [WindSageID] = new Master(5, "Ninja"),
        [HeadAbbotID] = new Master(6, "Rahip"),
        [PirateLordID] = new Master(7, "Korsan"),
        [TaoistMoonID] = new Master(10, "Taoist"),
    };

    public static async Task TalkAsync(NpcTalk talk)
    {
        var master = Masters[talk.Npc.NpcID];
        if (talk.Option is Teach or >= FirstSkill)
        {
            await TeachAsync(talk, master);
            return;
        }
        byte element = talk.Option switch { Water => Promotion.WaterTaoist, Fire => Promotion.FireTaoist, _ => 0 };
        if (talk.Option is Promote or Water or Fire)
        {
            string reason = await Promotion.PromoteAsync(talk.Client, master.Line, element, talk.Npc.NpcID.ToString());
            if (reason == null)
            {
                await SayAsync(talk, $"Tebrikler! Artık {Promotion.Name(talk.Client.Character.CurrentClass)} oldun.");
                return;
            }
            if (reason is "level" or "no_item")
            {
                await SayAsync(talk, Needs(talk.Client.Character.CurrentClass));
                return;
            }
        }
        await GreetAsync(talk, master);
    }

    private static Task GreetAsync(NpcTalk talk, Master master)
    {
        byte current = talk.Client.Character.CurrentClass;
        if (Promotion.Line(current) != master.Line)
            return SayAsync(talk, $"Yalnızca {master.Class} sınıfını terfi ettiririm. Kendi ustan bu salonda bir yerde.");
        if (Promotion.Rank(current) >= Promotion.MaxRank)
            return talk.Text($"Sen {Promotion.Name(current)} oldun; bir {master.Class} için en yüksek rütbe bu.")
                .Choice("Bana beceri öğret.", Teach)
                .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
                .ShowAsync();

        if (Promotion.ChoosesElement(current))
            return talk.Text($"Sen {Promotion.Name(current)} oldun. {Needs(current)} ")
                .Text("Bir taoist bir element seçer: su taoistleri iyileştirir ve canlandırır, ateş taoistleri düşmanlarını " +
                    "yakar. Bir kez seçilince değiştirilemez.")
                .Choice("Suyu seçiyorum.", Water)
                .Choice("Ateşi seçiyorum.", Fire)
                .Choice("Bana beceri öğret.", Teach)
                .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
                .ShowAsync();
        return talk.Text($"Sen {Promotion.Name(current)} oldun. {Needs(current)}")
            .Choice("Beni terfi ettir.", Promote)
            .Choice("Bana beceri öğret.", Teach)
            .Choice("Henüz değil.", MsgTaskDialog.NoOption)
            .ShowAsync();
    }

    // Lists the skills of the master's line, a page at a time, and learns the one chosen or
    // says what it still needs
    private static async Task TeachAsync(NpcTalk talk, Master master)
    {
        var client = talk.Client;
        if (Promotion.Line(client.Character.CurrentClass) != master.Line)
        {
            await SayAsync(talk, $"Yalnızca {master.Class} sınıfına öğretirim. Kendi ustan bu salonda bir yerde.");
            return;
        }

        // Nor the other element's spells to a taoist who chose one, nor those magictype lacks
        bool chose = Learning.ElementOf(client.Character.CurrentClass) != Learning.Element.Any;
        var taught = Learning.TaughtBy(master.Line)
            .Where(m => Learning.Unmet(client, m) is var reason && reason != "unknown_magic" &&
                !(chose && reason == "element"))
            .ToList();
        if (talk.Option >= FirstSkill && talk.Option < FirstPage)
        {
            int index = talk.Option - FirstSkill;
            if (index >= taught.Count)
                return;
            ushort magic = taught[index];
            string reason = await Learning.LearnAsync(client, magic, talk.Npc.NpcID.ToString());
            await SayAsync(talk, reason == null ? $"{Learning.NameOf(magic)} becerisini öğrendin." : Learning.Explain(reason, magic));
            return;
        }

        int page = talk.Option >= FirstPage ? talk.Option - FirstPage : 0;
        int first = page * SkillsPerPage;
        if (first >= taught.Count)
            return;
        talk.Text("Hangi beceriyi öğrenmek istiyorsun?");
        for (int i = first; i < System.Math.Min(first + SkillsPerPage, taught.Count); i++)
            talk.Choice(Learning.NameOf(taught[i]), (byte)(FirstSkill + i));
        if (first + SkillsPerPage < taught.Count)
            talk.Choice("Daha çok beceri.", (byte)(FirstPage + page + 1));
        await talk.Choice("Şimdi değil.", MsgTaskDialog.NoOption).ShowAsync();
    }

    private static string Needs(byte current)
    {
        byte level = Promotion.RequiredLevel(current);
        string next = Promotion.ChoosesElement(current) ? "bir su ya da ateş taoisti"
            : Promotion.Name((byte)(current + 1));
        return Promotion.RequiredItem(current) switch
        {
            Promotion.Emerald => $"Seviye {level}'de bana bir Zümrüt getir, seni {next} yapayım.",
            Promotion.Meteor => $"Seviye {level}'de bana bir Meteor getir, seni {next} yapayım.",
            Promotion.MoonBox => $"Seviye {level}'de bana bir AyKutusu getir, seni {next} yapayım.",
            _ => $"Seviye {level}'de seni {next} yapabilirim.",
        };
    }


    private static Task SayAsync(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .ShowAsync();
}
