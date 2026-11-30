namespace Fetih.Game.Npcs;

using Fetih.Game.Events;
using Fetih.Game.Tournaments;

// The Team PK Manager and the Skill Team PK Manager in Twin City: sign-up while it's open,
// prizes for the final eight's leaders
public static class TeamPkManager
{
    private const byte Face = 40;
    private const byte SignUp = 1, Claim = 2, Rules = 3;

    public static async Task TalkAsync(NpcTalk talk)
    {
        var ev = TeamPk.ByManager(talk.Npc.NpcID);
        var client = talk.Client;
        int group = TeamPk.GroupOf(client.Character.Level);
        switch (talk.Option)
        {
            case 0:
                talk.Text($"{ev.Title} her hafta yapılır. Arkadaşlarınla takım kur: her seviye grubunun ilk 8 takımı " +
                    "cömertçe ödüllendirilir, her maçta her savaşçı Tcrb ve 1.000 " +
                    "Onur Puanı kazanır. " + ScheduleText(ev, group));
                if (ev.PhaseOf(group) == TeamPk.Phase.SignUp || client.Team?.Leader != client)
                    talk.Choice("Varım!", SignUp);
                var reward = ev.RewardOf(client.ID);
                if (reward != null && !reward.Claimed)
                    talk.Choice("Ödülümüzü almak istiyorum.", Claim);
                await talk.Choice("Kuralları anlat.", Rules)
                    .Choice("İlgilenmiyorum.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case SignUp:
                var refused = await ev.SignUpAsync(client);
                if (refused != null)
                    await Say(talk, refused switch
                    {
                        "no_team" => "Bir takımda olmalısın. Önce takım liderin takımı yazdırır.",
                        "leader_first" => "Önce takım liderin takımı yazdırmalı.",
                        "started" => "Turnuva zaten başladı. Artık giriş yok.",
                        "signed_up" => "Zaten yazıldın.",
                        "level" => "Seviyen takımının seviye grubunun üstünde.",
                        "dead" => "Ölüyken yazılamazsın.",
                        "qualifier" => "Önce Arena Nitelendiricisi'nden ve Elit OÖ Turnuvası'ndan çık.",
                        _ => "Kayıtlar şu an açık değil. " + ScheduleText(ev, group),
                    });
                return;

            case Claim:
                var rank = ev.RewardOf(client.ID)?.Rank ?? 0;
                var failed = await ev.ClaimAsync(client);
                await Say(talk, failed switch
                {
                    null => rank switch
                    {
                        1 => "Tebrikler şampiyonlar! İşte ödülünüz.",
                        2 => "İkincilik için tebrikler! İşte ödülünüz.",
                        3 => "Üçüncülük için tebrikler! İşte ödülünüz.",
                        _ => "Son sekize kaldığınız için tebrikler! İşte ödülünüz.",
                    },
                    "claimed" => "Ödülünüzü zaten aldınız.",
                    "inventory_full" => "Lütfen önce envanterinde yer aç.",
                    _ => "Alacak ödülün yok. Son sekiz takımın liderleri ödüllerini bir sonraki turnuva açılana kadar alabilir.",
                });
                return;

            case Rules:
                await Say(talk, (ev.Capped
                    ? "Ekipman en çok Süper, tek delik, +4 ve seviye 120, asalet en çok Kont, " +
                      "alt sınıflar Şifacı hariç en çok evre 5 sayılır, paylaşılan savaş gücü hiç sayılmaz. "
                    : "") +
                    "Takımı olmayan oyuncular turnuva başlayınca dışarı gönderilir, takımı dağıtmak " +
                    $"hükmen yenilgidir. Her eleme maçı {TeamPk.KnockoutTime.TotalMinutes:0} dakika, " +
                    $"son sekiz kalınca {TeamPk.FinalTime.TotalMinutes:0} dakika sürer. Sonunda iki takım da ayaktaysa " +
                    "daha çok hasar veren kazanır.");
                return;
        }
    }

    private static string ScheduleText(TeamPk ev, int group)
    {
        if (ev.PhaseOf(group) == TeamPk.Phase.SignUp)
            return $"{TeamPk.GroupNames[group]} grubunun kayıtları şu an açık!";
        if (ev.PhaseOf(group) == TeamPk.Phase.Running)
            return $"{TeamPk.GroupNames[group]} grubu şu an savaşıyor.";
        var scheduled = ev.EventOf(group);
        if (scheduled == null)
            return string.Empty;
        var next = EventSchedule.NextSignUp(scheduled, Clock.Local(DateTime.UtcNow));
        return $"{TeamPk.GroupNames[group]} grubunun kayıtları {next?.ToString("dddd HH:mm", new System.Globalization.CultureInfo("tr-TR"))} itibarıyla açılır.";
    }

    private static Task Say(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
