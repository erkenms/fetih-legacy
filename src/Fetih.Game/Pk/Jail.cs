namespace Fetih.Game.Pk;

using System.Globalization;
using Fetih.Game.Npcs;

// The PK jail, map 6000 (PKerJail in GameMapEx.ini). Black names killed land here. The
// warden lets red names and lighter out for free; black names pay bail.
public static class Jail
{
    public const uint MapID = 6000;

    // The jail's revive point
    public const ushort X = 29, Y = 72;

    public const uint WardenID = 42;
    public const uint Bail = 500_000;
    private const byte WardenFace = 54;
    private static readonly string BailText = Bail.ToString("N0", CultureInfo.InvariantCulture);

    public static async Task<bool> SendAsync(Client client, string reason)
    {
        if (client.Character == null || !await Movement.TeleportAsync(client, MapID, X, Y))
            return false;
        await Chat.Talk.NoticeAsync(client, "Hapse gönderildin. Çıkmak için gardiyanla konuş.");
        LogEvents.For(typeof(Jail), LogEvents.PkJailed).Information(
            "{Name} was sent to jail with {Points} PK points ({Reason})",
            client.Character.Name, client.Character.KillPoints, reason);
        return true;
    }

    public static async Task WardenAsync(NpcTalk talk)
    {
        var client = talk.Client;
        bool black = client.Character.KillPoints >= Pking.BlackNamePoints;
        if (talk.Option == 0)
        {
            if (black)
                talk.Text($"{Pking.BlackNamePoints} ve üstü OÖ puanlı siyah isimliler çıkmak için " +
                        $"{BailText} gümüş kefalet ödemeli. Kırmızı isimliler bedava çıkar.")
                    .Choice($"{BailText} gümüş öderim.", 1)
                    .Choice("Burada kalmayı tercih ederim.", MsgTaskDialog.NoOption);
            else
                talk.Text("Artık burada kalmana gerek yok. Çıkmana yardım edeyim.")
                    .Choice("Tamam, sağ ol.", 1)
                    .Choice("Beni rahat bırak.", MsgTaskDialog.NoOption);
            await talk.Face(WardenFace).ShowAsync();
            return;
        }

        if (talk.Option != 1)
            return;
        if (black && !await Progress.ChangeSilverAsync(client, -Bail, "bail"))
        {
            await talk.Text($"{BailText} gümüşün yok.")
                .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
                .Face(WardenFace)
                .ShowAsync();
            return;
        }

        if (!await ReleaseAsync(client, black ? "bail" : "free") && black)
            await Progress.ChangeSilverAsync(client, Bail, "bail_refund");
    }

    public static async Task<bool> ReleaseAsync(Client client, string reason)
    {
        if (!await Movement.TeleportAsync(client, StartPosition.MapID, StartPosition.X, StartPosition.Y))
            return false;
        LogEvents.For(typeof(Jail), LogEvents.PkReleased).Information(
            "{Name} left jail with {Points} PK points ({Reason})",
            client.Character.Name, client.Character.KillPoints, reason);
        return true;
    }
}
