namespace Fetih.Game.Npcs;

using Fetih.Game.Tournaments;

// The Guild Contest Emissary and Guild PK Emissary in Twin City let guild members into the
// contest and their guild's match; the Awarders of places 1-8 pay leaders and deputies
public static class GuildPkNpcs
{
    private const byte Face = 9;
    private const byte Enter = 1, Rules = 2, ClaimContest = 3, ClaimTournament = 4;

    public static async Task ContestEmissaryAsync(NpcTalk talk)
    {
        switch (talk.Option)
        {
            case 0:
                talk.Text("Her Pazartesi 20:30 ile 22:30 arasında loncalar Lonca Yarışması'nda yarışır. Loncan için puan kazanmak üzere " +
                    "yarışma haritasındaki canavarları öldür. İlk 8 lonca Lonca OÖ Turnuvası'na girer.");
                if (GuildPk.ContestPhaseNow != GuildPk.Phase.Idle)
                    talk.Choice("Beni içeri al!", Enter);
                await talk.Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption).Face(Face).ShowAsync();
                return;
            case Enter:
                var refused = await GuildPk.EnterContestAsync(talk.Client);
                if (refused != null)
                    await Say(talk, refused switch
                    {
                        "no_guild" => "Lonca Yarışması'na yalnızca lonca üyeleri katılabilir.",
                        "dead" => "Ölüyken giremezsin.",
                        _ => "Lonca Yarışması şu an açık değil. Pazartesi 20:25'te açılır.",
                    });
                return;
        }
    }

    public static async Task PkEmissaryAsync(NpcTalk talk)
    {
        var client = talk.Client;
        switch (talk.Option)
        {
            case 0:
                var opponent = Social.Guilds.Of(client.ID) is { } m ? GuildPk.MatchOf(m.Guild.ID) : null;
                talk.Text(opponent != null
                    ? $"Loncan şu an {opponent} ile savaşıyor. Loncaya bir haftadan önce katılan üyeler girebilir."
                    : "Lonca Yarışması'nın ilk 8 loncası Lonca OÖ Turnuvası'nda savaşır: turlar Salı, " +
                      "Çarşamba ve Perşembe 20:30'da, final Cumartesi 21:30'da.");
                if (opponent != null)
                    talk.Choice("Beni savaşa götür!", Enter);
                await talk.Choice("Kuralları anlat.", Rules)
                    .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption).Face(Face).ShowAsync();
                return;
            case Enter:
                var refused = await GuildPk.EnterMatchAsync(client, DateTime.UtcNow);
                if (refused != null)
                    await Say(talk, refused switch
                    {
                        "new_member" => "Savaşmak için bir haftadan uzun süredir loncanda olmalısın.",
                        "not_playing" => "Loncanın şu an maçı yok.",
                        "dead" => "Ölüyken giremezsin.",
                        _ => "Şu an maç yok.",
                    });
                return;
            case Rules:
                await Say(talk, "Yarışmanın 1., 3., 5. ve 7. loncaları A Grubu'nu, 2., 4., 6. ve 8. loncaları B Grubu'nu oluşturur. " +
                    "Her lonca grubundaki diğer üç loncayla karşılaşır: galibiyet 3, beraberlik 1 puan. Sahanın ortasındaki " +
                    "bayrağı ele geçir: tuttuğun her saniye loncana bir puan kazandırır. Finalde " +
                    "iki grubun aynı sıradaki loncaları karşılaşır. Bir düşmanı yenmek ya da bir " +
                    "lonca üyesini canlandırmak sana bir Başarı kazandırır.");
                return;
        }
    }

    public static async Task AwarderAsync(NpcTalk talk)
    {
        int place = (int)(talk.Npc.NpcID - GuildPk.FirstAwarderID) + 1;
        var client = talk.Client;
        var now = DateTime.UtcNow;
        switch (talk.Option)
        {
            case 0:
                talk.Text($"Lonca Yarışması'nda ve Lonca OÖ Turnuvası'nda {place}. olan loncayı ödüllendiririm. " +
                    "Ödülü lonca lideri ya da bir yardımcısı alabilir.");
                if (Social.Guilds.Of(client.ID) is { } m)
                {
                    if (GuildPk.PrizeOf(m.Guild.ID, GuildPk.ContestPrize, now) is { Claimed: false })
                        talk.Choice("Lonca Yarışması ödülünü al.", ClaimContest);
                    if (GuildPk.PrizeOf(m.Guild.ID, GuildPk.TournamentPrize, now) is { Claimed: false })
                        talk.Choice("Lonca OÖ Turnuvası ödülünü al.", ClaimTournament);
                }
                await talk.Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption).Face(Face).ShowAsync();
                return;
            case ClaimContest:
            case ClaimTournament:
                byte kind = talk.Option == ClaimContest ? GuildPk.ContestPrize : GuildPk.TournamentPrize;
                var guild = Social.Guilds.Of(client.ID)?.Guild.ID ?? 0;
                int rank = GuildPk.PrizeOf(guild, kind, now)?.Rank ?? 0;
                var failed = await GuildPk.ClaimAsync(client, kind, place, now);
                await Say(talk, failed switch
                {
                    null => $"{rank}. sıra için tebrikler! İşte {GuildPk.ConquerPointsOf(kind, rank)} FP.",
                    "not_leader" => "Ödülü yalnızca lonca lideri ya da bir yardımcısı alabilir.",
                    "claimed" => "Loncanın ödülü zaten alındı.",
                    "other_awarder" => $"Loncan {rank}. oldu. Lütfen o sıranın Ödülcüsü'ne git.",
                    _ => "Loncanın alacak ödülü yok.",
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
