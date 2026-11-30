namespace Fetih.Game.Npcs;

// The mine union's assistants let players into a city's mine once they repeat the
// proverb they greeted them with
public static class Mines
{
    private sealed record Assistant(string Proverb, string[] Answers, uint MapID, ushort X, ushort Y);

    // The right answer is the one equal to the proverb
    private static readonly Dictionary<uint, Assistant> Assistants = new Dictionary<uint, Assistant>
    {
        [4293] = new Assistant("Alışkanlık ikinci doğadır.",
            new[] { "Alışkanlık birinci doğadır.", "Alışkanlık tek doğadır.", "Alışkanlık üçüncü doğadır.",
                "Alışkanlık ikinci doğadır." },
            1028, 148, 113),
        [125] = new Assistant("Ateşle suyun merhameti yoktur.",
            new[] { "Ateşle suyun sonu yoktur.", "Ateşle suyun merhameti yoktur.", "Ateşle rüzgarın merhameti yoktur.",
                "Ateşle suyun korkusu yoktur." },
            1025, 27, 69),
        [127] = new Assistant("Kendine yardım edene Tanrı da yardım eder.",
            new[] { "Başkasına yardım edene Tanrı da yardım eder.", "Dua edene Tanrı yardım eder.",
                "Kendine yardım edene Tanrı da yardım eder.", "Bekleyene Tanrı yardım eder." },
            1027, 136, 103),
    };

    public static IEnumerable<uint> AssistantIDs => Assistants.Keys;

    private const byte Quiz = 1, Again = 2, FirstAnswer = 10;
    private const byte Face = 9;

    public static async Task AssistantAsync(NpcTalk talk)
    {
        var assistant = Assistants[talk.Npc.NpcID];
        int answer = talk.Option - FirstAnswer;
        if (answer >= 0 && answer < assistant.Answers.Length)
        {
            if (assistant.Answers[answer] == assistant.Proverb)
            {
                await Movement.TeleportAsync(talk.Client, assistant.MapID, assistant.X, assistant.Y);
                return;
            }
            await talk.Text("Ah... yanlış cevap. Tekrar denemek ister misin?")
                .Choice("Tamam, bir daha deneyeyim.", Again)
                .Choice("Vazgeçiyorum.", MsgTaskDialog.NoOption)
                .Face(Face).ShowAsync();
            return;
        }

        if (talk.Option == Quiz)
        {
            talk.Text("Az önce hangi atasözünü söyledim?");
            for (int i = 0; i < assistant.Answers.Length; i++)
                talk.Choice(assistant.Answers[i], (byte)(FirstAnswer + i));
            await talk.Face(Face).ShowAsync();
            return;
        }

        await talk.Text($"{assistant.Proverb} Merhaba, ben maden birliğinin asistanıyım. Maden mağarasına girmek " +
                "istiyorsan önce bir soruma cevap vermelisin.")
            .Choice("Sorun değil.", Quiz)
            .Choice("Ne!", MsgTaskDialog.NoOption)
            .Face(Face).ShowAsync();
    }
}
