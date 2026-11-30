namespace Fetih.Game.Npcs;

using System.Globalization;

public static class ClanManager
{
    public const uint ID = 5533;
    private const byte Face = 7;
    private const byte Create = 1, Disband = 2, ConfirmDisband = 3;
    private const byte NameTyped = 10;
    private static readonly string CostText = Clans.CreateCost.ToString("N0", CultureInfo.InvariantCulture);
    private static readonly string FundText = Clans.CreateFund.ToString("N0", CultureInfo.InvariantCulture);

    public static async Task TalkAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var membership = Clans.Of(client.ID);
        switch (talk.Option)
        {
            case 0:
                talk.Text("Klan, omuz omuza savaşan arkadaşlardan oluşan bir ailedir. Senin için ne yapabilirim?");
                if (membership == null)
                    talk.Choice("Klan kur.", Create);
                else if (membership.Member.Rank == ClanRank.Leader)
                    talk.Choice("Klanımı dağıt.", Disband);
                await talk.Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption).Face(Face).ShowAsync();
                return;

            case Create:
                if (client.Character.Level < Clans.CreateLevel)
                    await Say(talk, $"Klan kurmak için seviye {Clans.CreateLevel}'e ulaşmalısın.");
                else
                    await talk.Text($"Klan kurmak {CostText} gümüş tutar; bunun {FundText} gümüşü " +
                            "klan fonu olur. Klanının adı ne olacak?")
                        .TextBox("Klan adı", NameTyped, Guilds.MaxNameLength)
                        .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
                        .Face(Face).ShowAsync();
                return;

            case NameTyped:
                var reason = await Clans.CreateAsync(client, talk.Input);
                await Say(talk, reason switch
                {
                    null => "Klanın kuruldu. Arkadaşlarını katılmaya davet et!",
                    "level" => $"Klan kurmak için seviye {Clans.CreateLevel}'e ulaşmalısın.",
                    "in_clan" => "Zaten bir klandasın.",
                    "silver" => $"Klan kurmak için {CostText} gümüş gerekir.",
                    "name_taken" => "Bu isim zaten alınmış.",
                    _ => $"Bu isim kullanılamaz. Boşluksuz, 2 ile {Guilds.MaxNameLength} arası harf ya da rakam kullan.",
                });
                return;

            case Disband:
                await talk.Text("Klanını dağıtmak istediğine emin misin?")
                    .Choice("Evet, dağıt.", ConfirmDisband)
                    .Choice("Fikrimi değiştirdim.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case ConfirmDisband:
                if (await Clans.DisbandAsync(client) != null)
                    await Say(talk, "Klanı yalnızca klan lideri dağıtabilir.");
                else
                    client.ActiveNpc = 0;
                return;
        }
    }

    private static Task Say(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
