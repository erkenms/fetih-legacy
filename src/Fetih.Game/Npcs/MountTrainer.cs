namespace Fetih.Game.Npcs;

using System.Globalization;
using Fetih.Game.Magic;

// Riding costs 50,000 silver
public static class MountTrainer
{
    public const uint ID = 5600;
    public const uint Cost = 50000;
    private const byte Face = 15, Learn = 1;
    private static readonly string CostText = Cost.ToString("N0", CultureInfo.InvariantCulture);

    public static async Task TalkAsync(NpcTalk talk)
    {
        var client = talk.Client;
        if (talk.Option != Learn)
        {
            await talk.Text($"Binicilik öğretirim. {CostText} gümüş karşılığında sana at binmeyi öğretebilirim.")
                .Choice("Bana at binmeyi öğret.", Learn)
                .Choice("Sadece geçiyordum.", MsgTaskDialog.NoOption)
                .Face(Face).ShowAsync();
            return;
        }

        if (client.Skills.TryGetSpell(Riding.MagicType, out _))
            await Say(talk, "Zaten at binmeyi biliyorsun.");
        else if (!Kernel.Magics.Exists(Riding.MagicType))
            await Say(talk, "Şu an binicilik öğretemem.");
        else if (!await Progress.ChangeSilverAsync(client, -Cost, "learn_riding"))
            await Say(talk, $"{CostText} gümüşün olunca gel.");
        else
        {
            await Casting.LearnAsync(client, Riding.MagicType, 0, "mount_trainer");
            await Say(talk, "You've learned Riding. Wear a steed and use the skill to get on it.");
        }
    }

    private static Task Say(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .Face(Face)
        .ShowAsync();
}
