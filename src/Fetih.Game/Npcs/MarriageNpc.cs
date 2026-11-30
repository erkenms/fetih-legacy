namespace Fetih.Game.Npcs;

// LoveStone in the market hands out the proposal cursor; Starlit ends a marriage
// for a Meteor Tear.
public static class MarriageNpc
{
    public const uint LoveStoneID = 390;
    public const uint StarlitID = 600055;

    private const byte Face = 6;
    private const byte AskPropose = 1, StartPropose = 2;
    private const byte AskDivorce = 1, ConfirmDivorce = 2;

    public static async Task LoveStoneAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var character = client.Character;
        if (Marriage.IsMarried(character))
        {
            await SayAsync(talk, $"Zaten {Marriage.SpouseOf(character)} ile evlisin.");
            return;
        }

        switch (talk.Option)
        {
            case 0:
                await talk.Text("Bazen kendini yalnız hissedip yolculuğunu paylaşacak birine ihtiyaç duyabilirsin. " +
                        "Evlenmek istediğin birini buldun mu?")
                    .Choice("Evet, ne yapmalıyım?", AskPropose)
                    .Choice("İlgilenmiyorum.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case AskPropose:
                await talk.Text("Evlilik, hayatını birlikte geçirme sözüdür. " +
                        "Doğru kişiyi bulduğuna emin misin?")
                    .Choice("Eminim.", StartPropose)
                    .Choice("Belki de değil.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case StartPropose:
                await client.SendAsync(MsgAction.ClientCommand(
                    client.ID, Marriage.ProposeCommand, character.X, character.Y));
                await SayAsync(talk, "Teklif etmek için sevdiğine tıkla. Kabul de edebilir, reddedebilir de.");
                return;
        }
    }

    public static async Task StarlitAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var character = client.Character;
        if (!Marriage.IsMarried(character))
        {
            await SayAsync(talk, "Evli değilsin.");
            return;
        }

        switch (talk.Option)
        {
            case 0:
                await talk.Text($"{Marriage.SpouseOf(character)} ile evlisin. " +
                        "Yollarınız ayrıldıysa bir Meteor Damlası karşılığında evliliğinizi bitirebilirim.")
                    .Choice("Boşanmak istiyorum.", AskDivorce)
                    .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case AskDivorce:
                await talk.Text($"{Marriage.SpouseOf(character)} ile boşanmak bir Meteor Damlası tutar. " +
                        "Emin misin?")
                    .Choice("Evet, boşanalım.", ConfirmDivorce)
                    .Choice("Fikrimi değiştirdim.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case ConfirmDivorce:
                string reason = await Marriage.DivorceAsync(client);
                await SayAsync(talk, reason switch
                {
                    null => "Evliliğin sona erdi. Artık özgürsün.",
                    "no_item" => "Boşanmak için bir Meteor Damlası gerekir.",
                    _ => "Evli değilsin.",
                });
                return;
        }
    }

    private static Task SayAsync(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
