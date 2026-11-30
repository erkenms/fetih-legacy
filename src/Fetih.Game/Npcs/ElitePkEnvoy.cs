namespace Fetih.Game.Npcs;

using Fetih.Game.Events;
using Fetih.Game.Tournaments;

// The Elite PK Envoy in Twin City: sign-up while it's open, prizes for the final eight
public static class ElitePkEnvoy
{
    public const uint ID = ElitePk.EnvoyID;
    private const byte Face = 9;
    private const byte SignUp = 1, Claim = 2, Rules = 3;

    public static async Task TalkAsync(NpcTalk talk)
    {
        var client = talk.Client;
        int group = ElitePk.GroupOf(client.Character.Level);
        switch (talk.Option)
        {
            case 0:
                talk.Text("Elit OÖ Turnuvası her hafta yapılır. Her seviye grubunun en iyi savaşçıları " +
                    "yalnızca şampiyon kalana kadar savaşır. " + ScheduleText(group));
                if (ElitePk.PhaseOf(group) == ElitePk.Phase.SignUp)
                    talk.Choice("Beni yaz!", SignUp);
                var reward = ElitePk.RewardOf(client.ID);
                if (reward != null && !reward.Claimed)
                    talk.Choice("Ödülümü al.", Claim);
                await talk.Choice("Kuralları anlat.", Rules)
                    .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption)
                    .Face(Face).ShowAsync();
                return;

            case SignUp:
                var refused = await ElitePk.SignUpAsync(client);
                if (refused != null)
                    await Say(talk, refused switch
                    {
                        "started" => "Seviye grubunun turnuvası zaten başladı. Artık giriş yok.",
                        "signed_up" => "Zaten yazıldın.",
                        "dead" => "Ölüyken yazılamazsın.",
                        "qualifier" => "Önce Arena Nitelendiricisi'nden çık.",
                        "team_pk" => "Bir takım turnuvasına katılıyorsun.",
                        _ => "Kayıtlar şu an açık değil. " + ScheduleText(group),
                    });
                return;

            case Claim:
                var rank = ElitePk.RewardOf(client.ID)?.Rank ?? 0;
                var failed = await ElitePk.ClaimAsync(client);
                await Say(talk, failed switch
                {
                    null => rank switch
                    {
                        1 => "Tebrikler şampiyon! İşte ödülün.",
                        2 => "İkincilik için tebrikler! İşte ödülün.",
                        3 => "Üçüncülük için tebrikler! İşte ödülün.",
                        _ => "Son sekize kaldığın için tebrikler! İşte ödülün.",
                    },
                    "claimed" => "Ödülünü zaten aldın.",
                    "inventory_full" => "Lütfen önce envanterinde yer aç.",
                    _ => "Alacak ödülün yok. Her turnuvanın son sekizi ödüllerini bir sonraki turnuva açılana kadar alabilir.",
                });
                return;

            case Rules:
                await Say(talk, "Maçların başlayana kadar bekleme odasında bekle; çıkmak hükmen yenilgidir. Her maç " +
                    "3 dakika, son sekiz kalınca 5 dakika sürer. Kimse düşmezse " +
                    "daha çok hasar veren kazanır. Her maç sana bir Elit OÖ Tcrb Paketi ve 1.000 Onur Puanı kazandırır. " +
                    "Bir kez kaybeden elenir.");
                return;
        }
    }

    private static string ScheduleText(int group)
    {
        if (ElitePk.PhaseOf(group) == ElitePk.Phase.SignUp)
            return $"{ElitePk.GroupNames[group]} grubunun kayıtları şu an açık!";
        if (ElitePk.PhaseOf(group) == ElitePk.Phase.Running)
            return $"{ElitePk.GroupNames[group]} grubu şu an savaşıyor.";
        var ev = ElitePk.EventOf(group);
        if (ev == null)
            return string.Empty;
        var next = EventSchedule.NextSignUp(ev, Clock.Local(DateTime.UtcNow));
        return $"{ElitePk.GroupNames[group]} grubunun kayıtları {next?.ToString("dddd HH:mm", new System.Globalization.CultureInfo("tr-TR"))} itibarıyla açılır.";
    }

    private static Task Say(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
