namespace Fetih.Game.Npcs;

// The market's NPCs of rebirth: Eternity for the first, Alex for the second (an Exemption
// Token in place of its quest) and CelestialTao putting a reborn player's attribute
// points back to allot
public static class Rebirths
{
    public const uint EternityID = 300500, AlexID = 3600, CelestialTaoID = 350050, SeerID = 46;

    // Option FirstClass + i chooses Rebirth.Classes[i], Confirm + i is reborn into it
    private const byte MoreClasses = 1, FirstClass = 10, Confirm = 20, Reallot = 1, ConfirmReallot = 2;
    private const byte OpenReincarnation = 1, WhereDew = 2, SeerFace = 6;
    private const int ClassesPerPage = 4;

    public static Task EternityAsync(NpcTalk talk) => TalkAsync(talk, 1, "bir GökçeTaş");

    public static Task AlexAsync(NpcTalk talk) => TalkAsync(talk, 2, "bir MuafiyetTokeni");

    public static Task SeerAsync(NpcTalk talk)
    {
        if (talk.Option == OpenReincarnation)
            return talk.OpenWindowAsync(MsgAction.Window.Reincarnation);
        if (talk.Option == WhereDew)
            return talk.Text("UnutkanÇiy'i Alışveriş Merkezi'nden ya da özel görevlerden alabilirsin.")
                .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
                .Face(SeerFace).ShowAsync();

        return talk.Text("From now on, have total control of your life! If you've been Reborn twice and are at least Level 110, just bring me some Oblivion Dew and I'll help you become Reincarnated! ")
            .Text("Ruh Göçü'nden sonra sınıf becerilerin seviye 1'e döner, ama Seviye 110'a yeniden ulaştığında eski seviyelerine kavuşur. ")
            .Text("Şimdiki dahil üç hayatında da sınıfın aynıysa, iş merkezindeki sınıf eğitmeninden Saf Becerileri öğrenebilirsin.")
            .Choice("Ruh Göçü yapmak istiyorum.", OpenReincarnation)
            .Choice("Çiy'i nereden bulurum?", WhereDew)
            .Choice("Şimdi değil.", MsgTaskDialog.NoOption)
            .Face(SeerFace).ShowAsync();
    }

    private static async Task TalkAsync(NpcTalk talk, byte life, string item)
    {
        var character = talk.Client.Character;
        if (talk.Option >= Confirm && talk.Option < Confirm + Rebirth.Classes.Length)
        {
            byte chosen = Rebirth.Classes[talk.Option - Confirm];
            string reason = await Rebirth.RebirthAsync(talk.Client, life, chosen, talk.Npc.NpcID.ToString());
            if (reason == null)
            {
                await SayAsync(talk, $"Yeniden doğdun; artık seviye {Rebirth.NewLevel} bir {Promotion.Name(chosen)} oldun. " +
                    "Ekipmanın en düşük seviyesine döndü, bazı becerilerin de onunla birlikte.");
                return;
            }
            if (reason != "class")
            {
                await SayAsync(talk, Explain(talk, life, item, reason));
                return;
            }
        }

        string unmet = Rebirth.Unmet(talk.Client, life, Rebirth.Classes[0]);
        if (unmet != null && unmet != "no_item")
        {
            await SayAsync(talk, Explain(talk, life, item, unmet));
            return;
        }

        if (talk.Option >= FirstClass && talk.Option < FirstClass + Rebirth.Classes.Length)
        {
            int index = talk.Option - FirstClass;
            await talk.Text($"Seviye {Rebirth.NewLevel} bir {Promotion.Name(Rebirth.Classes[index])} olacaksın " +
                    $"ve {item} gidecek. Bu geri alınamaz. Emin misin?")
                .Choice("Eminim.", (byte)(Confirm + index))
                .Choice("Bir daha düşüneyim.", MsgTaskDialog.NoOption)
                .ShowAsync();
            return;
        }

        int first = talk.Option == MoreClasses ? ClassesPerPage : 0;
        if (first == 0)
            talk.Text(Needs(character.CurrentClass, life, item));
        talk.Text(" Bir sonraki hayatını nasıl yaşayacaksın?");
        for (int i = first; i < first + ClassesPerPage && i < Rebirth.Classes.Length; i++)
            talk.Choice(Promotion.Name(Rebirth.Classes[i]) + ".", (byte)(FirstClass + i));
        if (first == 0)
            talk.Choice("Diğer sınıflar.", MoreClasses);
        await talk.Choice("Şimdi değil.", MsgTaskDialog.NoOption).ShowAsync();
    }

    private static string Needs(byte currentClass, byte life, string item) =>
        $"Sınıfının ustası seviye {Rebirth.RequiredLevel(currentClass)}'de, {item} karşılığında, istediği sınıfta seviye " +
        $"{Rebirth.NewLevel}'dan{(life == 1 ? "" : " ikinci kez")} yeniden doğabilir. Giyili ekipman " +
        "en düşük seviyesine döner ve bazı beceriler geride kalır, ama yeni hayatta daha çok özellik puanı olur.";

    private static string[] Explain(NpcTalk talk, byte life, string item, string reason)
    {
        byte current = talk.Client.Character.CurrentClass;
        return reason switch
        {
            "max_rebirths" => new[] { "Zaten iki kez İntibah yaptın. Kimse üçüncü kez yeniden doğamaz." },
            "other_rebirth" => new[] { life == 1
                ? "Zaten İntibah yaptın. Buradaki Alex, ikinci İntibah'ı arayanlara yardım eder."
                : "İkinci İntibah'ı aramadan önce bir kez yeniden doğmalısın. Buradaki Eternity sana yardım edebilir." },
            "promotion" => new[] { "Yalnızca bir sınıfın ustası yeniden doğabilir: önce en yüksek rütbeye terfi et. ",
                Needs(current, life, item) },
            "level" or "no_item" => new[] { Needs(current, life, item) },
            _ => new[] { "Şu an sana yardım edemem." },
        };
    }

    public static async Task CelestialTaoAsync(NpcTalk talk)
    {
        var client = talk.Client;
        string reason = Rebirth.ReallotUnmet(client.Character);
        if (reason == null && talk.Option == ConfirmReallot)
            reason = await Rebirth.ReallotAsync(client, talk.Npc.NpcID.ToString());
        if (reason == null && talk.Option == ConfirmReallot)
        {
            await SayAsync(talk, $"Tamam. Yeniden dağıtacağın {client.Character.AttributePoints} özellik puanın var.");
            return;
        }
        if (reason == "not_reborn")
        {
            await SayAsync(talk, "Özellik puanlarını yalnızca İntibah yapmış olanlar yeniden dağıtabilir.");
            return;
        }
        if (reason == "level")
        {
            await SayAsync(talk, "Seviye 70'te gel, özellik puanlarını yeniden dağıtmana izin vereyim.");
            return;
        }
        if (talk.Option == Reallot)
        {
            await talk.Text("Gücün, çevikliğin, dayanıklılığın ve ruhun her hayatın başladığı yere döner, " +
                    "geri kalanların hepsi yeniden dağıtılacak puan olur. Emin misin?")
                .Choice("Eminim.", ConfirmReallot)
                .Choice("Şimdi değil.", MsgTaskDialog.NoOption)
                .ShowAsync();
            return;
        }
        await talk.Text("İntibah yapmış bir kahraman seviye 70'i geçince özellik puanlarını yeniden dağıtabilir.")
            .Choice("Yeniden dağıtayım.", Reallot)
            .Choice("Şimdi değil.", MsgTaskDialog.NoOption)
            .ShowAsync();
    }

    // Each text is its own part of the dialog, as one can't be longer than 255 bytes
    private static Task SayAsync(NpcTalk talk, params string[] texts)
    {
        foreach (var text in texts)
            talk.Text(text);
        return talk.Choice("Anlıyorum.", MsgTaskDialog.NoOption).ShowAsync();
    }
}
