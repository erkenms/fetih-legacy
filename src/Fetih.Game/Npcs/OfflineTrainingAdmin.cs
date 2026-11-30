namespace Fetih.Game.Npcs;

using Fetih.Game.Training;

// The offline training ground's admin (client npc.ini NpcType301): shows the training
// result to claim (StrRes 11003), or takes others back to Twin City
public static class OfflineTrainingAdmin
{
    public const uint ID = 6010;
    private const byte Leave = 1;

    public static async Task TalkAsync(NpcTalk talk)
    {
        var client = talk.Client;
        if (OfflineTraining.IsTraining(client.Character))
        {
            await OfflineTraining.ShowResultAsync(client);
            return;
        }
        if (talk.Option == Leave)
        {
            await Movement.TeleportAsync(client, StartPosition.MapID, StartPosition.X, StartPosition.Y);
            return;
        }
        await talk.Text("Burada eğitim yapmıyorsun. Seni İkiz Şehir'e geri göndereyim mi?")
            .Choice("Evet, lütfen.", Leave)
            .Choice("Henüz değil.", MsgTaskDialog.NoOption)
            .ShowAsync();
    }
}
