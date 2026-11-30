namespace Fetih.Game.Npcs;

using static Fetih.Game.Items.Upgrading;

// The market's two upgraders. Both work on worn gear, picked by slot, and never fail. The artisan raises quality for dragonballs and level for meteors, as many
// as the upgrade's difficulty asks, and not past level 120; the other raises level for one
// dragonball. Neither goes past the player's own level.
public static class Upgraders
{
    public const uint ArtisanID = 10062;
    public const uint DragonBallUpgraderID = 7050;

    // Options: a menu page, then a slot, then the confirmation, each slot's position added
    // to the step's base
    private const byte LevelMenu = 1, LevelMenuMore = 2, QualityMenu = 3, QualityMenuMore = 4, DegradeMenu = 5;
    private const byte LevelAsk = 20, LevelDo = 10, QualityAsk = 30, QualityDo = 40, More = 1, Back = 0;
    private const byte Face = 6, DragonBallFace = 28;

    public static async Task ArtisanAsync(NpcTalk talk)
    {
        byte option = talk.Option;
        switch (option)
        {
            case LevelMenu or QualityMenu:
                await SlotsAsync(talk, Face, option == LevelMenu ? LevelAsk : QualityAsk, firstHalf: true,
                    option == LevelMenu ? LevelMenuMore : QualityMenuMore);
                return;
            case LevelMenuMore or QualityMenuMore:
                await SlotsAsync(talk, Face, option == LevelMenuMore ? LevelAsk : QualityAsk, firstHalf: false,
                    option == LevelMenuMore ? LevelMenu : QualityMenu);
                return;
            case DegradeMenu:
                await talk.OpenWindowAsync(MsgAction.Window.DegradeEquipment);
                return;
        }

        if (Slot(option, LevelAsk) is { } levelSlot)
            await AskAsync(talk, levelSlot, Upgrade.Level, LevelDo);
        else if (Slot(option, QualityAsk) is { } qualitySlot)
            await AskAsync(talk, qualitySlot, Upgrade.Quality, QualityDo);
        else if (Slot(option, LevelDo) is { } levelDo)
            await DoAsync(talk, levelDo, Upgrade.Level, Meteor, MeteorCostOf(talk, levelDo), Face);
        else if (Slot(option, QualityDo) is { } qualityDo)
            await DoAsync(talk, qualityDo, Upgrade.Quality, DragonBall, DragonBallCostOf(talk, qualityDo), Face);
        else
            await talk.Text("Merhaba! İtem kalitesini her zaman başarıyla yükseltirim, ama Zanaatkar Rüzgar'dan " +
                    "birkaç ejder topu fazla isterim. İtem seviyesini yükseltip düşürebilirim de. Nasıl yardımcı olabilirim?")
                .Choice("Kalite Yükselt", QualityMenu)
                .Choice("Seviye Yükselt", LevelMenu)
                .Choice("Ekipman Düşür", DegradeMenu)
                .Face(Face).ShowAsync();
    }

    public static async Task DragonBallUpgraderAsync(NpcTalk talk)
    {
        byte option = talk.Option;
        if (option == More)
        {
            await talk.Text("O yüksek seviyeli ekipmanı yükseltemez, ama ben yükseltirim. Neyi yükselteceksin?")
                .Choice("Ring", LevelAsk + (byte)ItemPosition.Ring)
                .Choice("Boots", LevelAsk + (byte)ItemPosition.Boots)
                .Choice("Önceki Seçenekler", Back)
                .Face(DragonBallFace).ShowAsync();
            return;
        }
        if (Slot(option, LevelAsk) is { } slot)
        {
            await DoAsync(talk, slot, Upgrade.Level, DragonBall, 1, DragonBallFace, capAtMaxLevel: false);
            return;
        }

        await talk.Text("BüyüZanaatkarı ekipmanının seviyesini ve kalitesini her zaman yükseltir, ama " +
                "yüksek seviyeli ekipmanı yükseltemez. Ben her seviye yükseltmesi için bir ejder topu alırım.")
            .Choice("Başlık", LevelAsk + (byte)ItemPosition.Headwear)
            .Choice("Necklace", LevelAsk + (byte)ItemPosition.Necklace)
            .Choice("Armor", LevelAsk + (byte)ItemPosition.Armor)
            .Choice("Ana Silah", LevelAsk + (byte)ItemPosition.RightHand)
            .Choice("İkinci Silah", LevelAsk + (byte)ItemPosition.LeftHand)
            .Choice("Diğer Seçenekler", More)
            .Face(DragonBallFace).ShowAsync();
    }

    private static Task SlotsAsync(NpcTalk talk, byte face, byte step, bool firstHalf, byte other)
    {
        talk.Text("Hangi tür itemi yükseltmek istersin?");
        if (firstHalf)
            talk.Choice("Başlık", (byte)(step + (byte)ItemPosition.Headwear))
                .Choice("Necklace", (byte)(step + (byte)ItemPosition.Necklace))
                .Choice("Armor", (byte)(step + (byte)ItemPosition.Armor))
                .Choice("Ana Silah", (byte)(step + (byte)ItemPosition.RightHand))
                .Choice("İkinci Silah", (byte)(step + (byte)ItemPosition.LeftHand))
                .Choice("Diğer Seçenekler", other);
        else
            talk.Choice("Ring", (byte)(step + (byte)ItemPosition.Ring))
                .Choice("Boots", (byte)(step + (byte)ItemPosition.Boots))
                .Choice("Önceki Seçenekler", other);
        return talk.Face(face).ShowAsync();
    }

    private static async Task AskAsync(NpcTalk talk, ItemPosition slot, Upgrade upgrade, byte doStep)
    {
        var (item, _, reason) = Check(talk.Client, slot, upgrade, capAtMaxLevel: true);
        if (reason != null)
        {
            await SayAsync(talk, Explain(reason), Face);
            return;
        }
        string cost = upgrade == Upgrade.Level
            ? $"{MeteorCost(item.TypeID)} meteor"
            : $"{DragonBallCost(item.TypeID)} ejder topu";
        await talk.Text($"Bu yükseltme {cost} tutar. Olur mu?")
            .Choice("Evet!", (byte)(doStep + (byte)slot))
            .Choice("Hayır, sağ ol.", MsgTaskDialog.NoOption)
            .Face(Face).ShowAsync();
    }

    private static async Task DoAsync(NpcTalk talk, ItemPosition slot, Upgrade upgrade, uint gemType, int cost,
        byte face, bool capAtMaxLevel = true)
    {
        string reason = await UpgradeAsync(talk.Client, slot, upgrade, gemType, cost, capAtMaxLevel,
            talk.Npc.NpcID.ToString());
        await SayAsync(talk, reason == null ? "Tamamdır. Yeni ekipmanının keyfini çıkar!" : Explain(reason, cost, gemType), face);
    }

    // The cost asked for may have changed since; it's worked out again from the gear worn now
    private static int MeteorCostOf(NpcTalk talk, ItemPosition slot) =>
        talk.Client.Equipment?[slot] is { } item ? MeteorCost(item.TypeID) : 0;

    private static int DragonBallCostOf(NpcTalk talk, ItemPosition slot) =>
        talk.Client.Equipment?[slot] is { } item ? DragonBallCost(item.TypeID) : 0;

    // The slot an option names under a step's base: base plus the slot's position
    private static ItemPosition? Slot(byte option, byte step) =>
        option > step && option - step is var position && position <= (byte)ItemPosition.Boots &&
        System.Array.IndexOf(Slots, (ItemPosition)position) >= 0 ? (ItemPosition)position : null;

    private static Task SayAsync(NpcTalk talk, string text, byte face) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(face).ShowAsync();
}
