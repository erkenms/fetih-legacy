namespace Fetih.Game.Npcs;

using static Fetih.Game.Packets.MsgUserAttrib;

// The market's Mark.Controller, CPAdmin, SurgeonMiracle, NameRegistrar and RefineryStabilizer
public static class Market
{
    public const uint MapID = 1036;
    public const uint MarkControllerID = 45, CPAdminID = 2071, SurgeonMiracleID = 3381, NameRegistrarID = 7935;
    public const uint RefineryStabilizerID = Refinery.StabilizerID;
    private const byte OpenStabilization = 1, StabilizerFace = 51;

    // CPAdmin pays these for a DragonBall and a DragonBall Scroll
    public const uint DragonBallCPs = 215, DragonBallScrollCPs = 2150;

    private const byte Leave = 1, DragonBall = 1, DragonBallScroll = 2, ChangeSize = 1, ConfirmSize = 2, OpenChangeName = 1;
    private const byte MarkControllerFace = 156, CPAdminFace = 7, SurgeonFace = 67, NameRegistrarFace = 31;

    // Points per stone from ItemSolidify.ini, points per level from info.ini (help459)
    public static Task RefineryStabilizerAsync(NpcTalk talk)
    {
        if (talk.Option == OpenStabilization)
            return talk.OpenWindowAsync(MsgAction.Window.Stabilization);
        return talk.Text("Merhaba! Kalıcı Taşların gücüyle bir Rafineriyi sabitleyip ")
            .Text("geçici Rafineriyi kalıcı yapabilirim. Bir Kalıcı Taş 10, bir Büyük ")
            .Text("Kalıcı Taş 100 Sabitleme Puanı verir. Her Rafineri seviyesinin kendi puan ihtiyacı var, ancak ")
            .Text("yeterince puanla sabitleyebilirim. Şimdi bir Rafineri sabitlemek ister misin?")
            .Choice("Evet.", OpenStabilization)
            .Choice("Hayır.", MsgTaskDialog.NoOption)
            .Face(StabilizerFace).ShowAsync();
    }

    public static Task NameRegistrarAsync(NpcTalk talk)
    {
        if (talk.Option == OpenChangeName)
            return talk.OpenWindowAsync(MsgAction.Window.ChangeName);
        return talk.Text($"İyi günler! Hayatında yeni bir sayfa açmak istersen {NameChange.CostCPs} FP karşılığında yeni bir isim alabilirsin. ")
            .Text("Ama dikkatli seç, her oyuncunun hayatı boyunca tek bir hakkı var! Yeni ismin tekrar girdiğinde geçerli olur.")
            .Choice("Tamam, işte FP'lerim!", OpenChangeName)
            .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
            .Face(NameRegistrarFace).ShowAsync();
    }

    // Back to where the player came in from; Twin City when that isn't known, as after
    // logging in at the market
    public static async Task MarkControllerAsync(NpcTalk talk)
    {
        if (talk.Option != Leave)
        {
            await talk.Text("Marketten çıkmak ister misin? Seni bedavaya ışınlayabilirim.")
                .Choice("Evet, sağ ol.", Leave)
                .Choice("Hayır, burada kalacağım.", MsgTaskDialog.NoOption)
                .Face(MarkControllerFace).ShowAsync();
            return;
        }
        var client = talk.Client;
        var (map, x, y) = client.MarketReturn ?? (StartPosition.MapID, StartPosition.X, StartPosition.Y);
        if (!await Movement.TeleportAsync(client, map, x, y))
            await Movement.TeleportAsync(client, StartPosition.MapID, StartPosition.X, StartPosition.Y);
    }

    public static async Task CPAdminAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var (item, name, cps) = talk.Option switch
        {
            DragonBall => (Combat.Loot.DragonBall, "DragonBall", DragonBallCPs),
            DragonBallScroll => (Using.DragonBallScroll, "EjderTopu Parşömeni", DragonBallScrollCPs),
            _ => (0u, null, 0u),
        };
        if (name == null)
        {
            await talk.Text($"Bir EjderTopu'nu {DragonBallCPs} FP'ye, bir EjderTopu Parşömeni'ni " +
                    $"{DragonBallScrollCPs} FP'ye çevirebilirim. Hangisini alacaksın?")
                .Choice("Bir EjderTopu çevir.", DragonBall)
                .Choice("Bir EjderTopu Parşömeni çevir.", DragonBallScroll)
                .Choice("Hiçbir şeyim yok.", MsgTaskDialog.NoOption)
                .Face(CPAdminFace).ShowAsync();
            return;
        }

        if (!await ItemActions.TakeAsync(client, item, 1, "cp_exchange"))
        {
            await Say(talk, $"Sende {name} yok!", "Kusura bakma.", CPAdminFace);
            return;
        }
        await Progress.ChangeConquerPointsAsync(client, cps, "cp_exchange");
        await Say(talk, "Yeni FP'lerinin tadını çıkar!", "Çıkaracağım.", CPAdminFace);
    }

    // A DragonBall swaps the agile and muscular bodies of the player's gender
    public static async Task SurgeonMiracleAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var character = client.Character;
        if (talk.Option == ChangeSize)
        {
            await talk.Text("Bu sana bir EjderTopu'na mal olacak. Emin misin?")
                .Choice("İşte bir EjderTopu.", ConfirmSize)
                .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
                .Face(SurgeonFace).ShowAsync();
            return;
        }
        if (talk.Option != ConfirmSize)
        {
            await talk.Text("Boyunu değiştirip çok daha sevimli olmak ister misin? " +
                    "İşte sana değerli bir fırsat.")
                .Choice("Boyumu değiştirmek istiyorum.", ChangeSize)
                .Choice("Değiştirmek istemiyorum.", MsgTaskDialog.NoOption)
                .Face(SurgeonFace).ShowAsync();
            return;
        }

        uint before = character.Mesh;
        uint body = OtherBody(before);
        if (body == 0)
            return;
        if (!await ItemActions.TakeAsync(client, Combat.Loot.DragonBall, 1, "body_size"))
        {
            await Say(talk, "Sende EjderTopu yok.", "Anlıyorum.", SurgeonFace);
            return;
        }
        character.Mesh = body;
        var look = new MsgUserAttrib(client.ID, AttributeType.Mesh, client.Life.Mesh(character));
        await client.SendAsync(look);
        await Movement.SendToViewAsync(client, look);
        LogEvents.For(typeof(Market), LogEvents.CharacterBody).Information(
            "{Name} changed body {Before} to {Body}", character.Name, before, body);
        await Say(talk, "Tamamdır. Yeni görünüşünü nasıl buldun?", "Teşekkürler.", SurgeonFace);
    }

    public static uint OtherBody(uint body) => (BodyType)body switch
    {
        BodyType.AgileMale => (uint)BodyType.MuscularMale,
        BodyType.MuscularMale => (uint)BodyType.AgileMale,
        BodyType.AgileFemale => (uint)BodyType.MuscularFemale,
        BodyType.MuscularFemale => (uint)BodyType.AgileFemale,
        _ => 0,
    };

    private static Task Say(NpcTalk talk, string text, string reply, byte face) => talk
        .Text(text)
        .Choice(reply, MsgTaskDialog.NoOption)
        .Face(face)
        .ShowAsync();
}
