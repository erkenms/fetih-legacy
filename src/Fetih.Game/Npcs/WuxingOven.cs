namespace Fetih.Game.Npcs;

// The market's Wuxing Oven (320,224) composes +n items, and Ethereal (320,228) beside it
// enchants gear with gems in it. Both only open the client's window for it.
public static class WuxingOven
{
    public const uint OvenID = 35016, EtherealID = 35015;

    private const byte Compose = 1, Enchant = 2, HowToCompose = 3, Back = 4;
    private const byte Face = 67;

    public static async Task OvenAsync(NpcTalk talk)
    {
        switch (talk.Option)
        {
            case Compose:
                await talk.OpenWindowAsync(MsgAction.Window.Compose);
                return;
            case Enchant:
                await OpenEnchantAsync(talk);
                return;
        }
        await talk.Text("Wuxing Fırını küçük itemleri ekipmanına yakarak bonus seviyesini, " +
                "cevherleri yakarak da fazladan HP verir. İçine ne koyacaksın?")
            .Choice("+n item bileştir.", Compose)
            .Choice("Ekipmanımı büyüle.", Enchant)
            .Choice("Şimdilik hiçbir şey.", MsgTaskDialog.NoOption)
            .Face(Face).ShowAsync();
    }

    public static async Task EtherealAsync(NpcTalk talk)
    {
        switch (talk.Option)
        {
            case Enchant:
                await OpenEnchantAsync(talk);
                return;
            case HowToCompose:
                await talk.Text($"Wuxing Fırını'na bir +n item koy, sonra küçük item olarak aynı türden +1 ile +{Composing.MaxMinorPlus} arası " +
                        "itemler ya da +n Taşlar koy. Her küçük item kendi bonus seviyesine göre bileşim puanı ekler, " +
                        "puanlar dolunca ana item bir seviye yükselir. " +
                        $"+{Composing.MaxPlus}'e kadar asla başarısız olmaz.")
                    .Choice("Anlıyorum.", Back)
                    .Face(Face).ShowAsync();
                return;
        }
        await talk.Text("Wuxing Fırınım ile ekipmanını bir cevherle büyüleyebilirim; büyülenmiş ekipman " +
                "en yüksek HP'ni artırır. Tekrar büyülersen daha yüksek bir sonuç eskisinin yerini alır, " +
                "daha düşüğü ise onu olduğu gibi bırakır. Yanımdaki fırında +n item de bileştirebilirsin.")
            .Choice("Ekipmanımı büyüle.", Enchant)
            .Choice("+n item nasıl bileştirilir?", HowToCompose)
            .Choice("Sadece bakıyorum.", MsgTaskDialog.NoOption)
            .Face(Face).ShowAsync();
    }

    private static Task OpenEnchantAsync(NpcTalk talk)
    {
        var client = talk.Client;
        client.ActiveNpc = 0;
        return client.SendAsync(MsgAction.ClientCommand(client.ID, MsgAction.EnchantWindow,
            client.Character.X, client.Character.Y));
    }
}
