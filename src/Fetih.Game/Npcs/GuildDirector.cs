namespace Fetih.Game.Npcs;

using System.Globalization;

public static class GuildDirector
{
    public const uint ID = 10003;
    private const byte Face = 7;
    private const byte Create = 1, Disband = 2, Transfer = 3, ConfirmDisband = 4;
    private const byte NameTyped = 10, MemberTyped = 11;
    private static readonly string CostText = Guilds.CreateCost.ToString("N0", CultureInfo.InvariantCulture);

    public static async Task TalkAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var membership = Guilds.Of(client.ID);
        switch (talk.Option)
        {
            case 0:
                talk.Text("Selamlar! Ben lonca müdürüyüm; loncaların yönetiminden ben sorumluyum. " +
                    "Benimle ne işin var?");
                if (membership == null)
                    talk.Choice("Lonca kur.", Create);
                else if (membership.Member.Rank == GuildRank.Leader)
                    talk.Choice("Loncamı dağıt.", Disband).Choice("Liderliği devret.", Transfer);
                await talk.Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption).Face(Face).ShowAsync();
                return;

            case Create:
                if (client.Character.Level < Guilds.CreateLevel)
                    await Say(talk, $"Lonca kurmak için seviye {Guilds.CreateLevel}'e ulaşmalısın.");
                else
                    await talk.Text($"Lonca kurmak {CostText} gümüş tutar. Loncanın adı ne olacak?")
                        .TextBox("Lonca adı", NameTyped, Guilds.MaxNameLength)
                        .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
                        .Face(Face).ShowAsync();
                return;

            case NameTyped:
                var reason = await Guilds.CreateAsync(client, talk.Input);
                await Say(talk, reason switch
                {
                    null => "Loncan kuruldu. İyi yönet!",
                    "level" => $"Lonca kurmak için seviye {Guilds.CreateLevel}'e ulaşmalısın.",
                    "in_guild" => "Zaten bir loncadasın.",
                    "silver" => $"Lonca kurmak için {CostText} gümüş gerekir.",
                    "name_taken" => "Bu isim zaten alınmış.",
                    _ => $"Bu isim kullanılamaz. Boşluksuz, 2 ile {Guilds.MaxNameLength} arası harf ya da rakam kullan.",
                });
                return;

            case Disband:
                await talk.Text("Loncanı dağıtmak hafife alınacak bir karar değil. Emin misin?")
                    .Choice("Dağıtmaya karar verdim.", ConfirmDisband)
                    .Choice("Fikrimi değiştirdim.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case ConfirmDisband:
                if (await Guilds.DisbandAsync(client) != null)
                    await Say(talk, "Loncayı yalnızca lonca lideri dağıtabilir.");
                else
                    client.ActiveNpc = 0;
                return;

            case Transfer:
                await talk.Text("Senden sonra loncayı kim yönetecek?")
                    .TextBox("Üye adı", MemberTyped, 15)
                    .Choice("Bir düşüneyim.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case MemberTyped:
                var refused = await Guilds.TransferAsync(client, talk.Input);
                await Say(talk, refused switch
                {
                    null => $"Loncayı artık {talk.Input} yönetiyor.",
                    "not_member" => $"Loncanda {talk.Input} adında bir üye yok.",
                    "self" => "Loncayı zaten sen yönetiyorsun.",
                    _ => "Liderliği yalnızca lonca lideri devredebilir.",
                });
                return;
        }
    }

    private static Task Say(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
