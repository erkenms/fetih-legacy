namespace Fetih.Game.Quests;

using Fetih.Game.Npcs;

// What an NPC says about quests before its own dialog: it lists the quests it gives that
// the player can take and the ones it finishes that are done. Talking to it also finishes
// talk steps. "Something else" goes on to the NPC's own dialog.
public static class QuestDialog
{
    private const byte Pick = 1, Confirm = 50, Other = 100;
    private const int Line = 200;

    // Opening the dialog; false when the NPC has nothing to say about quests
    public static async Task<bool> OpenAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var log = client.Quests;
        log.InDialog = false;
        log.Choices.Clear();
        bool talked = await Questing.TalkedToAsync(client, talk.Npc.NpcID);
        log.Choices.AddRange(Finishable(client, talk.Npc.NpcID).Concat(Offered(client, talk.Npc.NpcID)).Select(q => q.ID));
        if (log.Choices.Count == 0 && !talked)
            return false;

        log.InDialog = true;
        talk.Text(talked ? "You've done what was asked of you here." : "I have work for you.");
        for (int i = 0; i < log.Choices.Count; i++)
        {
            var quest = Kernel.Quests.Find(log.Choices[i]);
            bool done = log.Status(quest.ID) == QuestStatus.Accepted;
            talk.Choice(done ? $"{quest.Name} (done)" : quest.Name, (byte)(Pick + i));
        }
        if (Dialogs.HasOwn(talk.Npc))
            talk.Choice("Something else.", Other);
        await talk.Choice("Goodbye.", MsgTaskDialog.NoOption).ShowAsync();
        return true;
    }

    // An answer while the quest page is open; false hands it back to the NPC's own dialog
    public static async Task<bool> AnswerAsync(NpcTalk talk)
    {
        var log = talk.Client.Quests;
        if (!log.InDialog)
            return false;
        if (talk.Option == Other)
        {
            log.InDialog = false;
            return false;
        }

        int index = talk.Option >= Confirm ? talk.Option - Confirm : talk.Option - Pick;
        var quest = index >= 0 && index < log.Choices.Count ? Kernel.Quests.Find(log.Choices[index]) : null;
        if (quest == null)
            return true;
        bool finishing = log.Status(quest.ID) == QuestStatus.Accepted;

        if (talk.Option < Confirm)
        {
            foreach (var part in Split(finishing ? quest.Summary : quest.Text ?? quest.Summary))
                talk.Text(part);
            await talk.Choice(finishing ? "It's done." : "I'll do it.", (byte)(Confirm + index))
                .Choice("Not now.", MsgTaskDialog.NoOption)
                .ShowAsync();
            return true;
        }

        log.InDialog = false;
        if (finishing ? await Questing.CompleteAsync(talk.Client, quest.ID) : await Questing.AcceptAsync(talk.Client, quest.ID))
            await talk.Text(finishing ? "Well done." : quest.Summary ?? "Good luck.")
                .Choice("Goodbye.", MsgTaskDialog.NoOption)
                .ShowAsync();
        return true;
    }

    private static IEnumerable<Quest> Finishable(Client client, uint npcID) =>
        client.Quests.Accepted
            .Select(r => (Row: r, Quest: Kernel.Quests.Find(r.TaskID)))
            .Where(x => x.Quest?.Finisher == npcID && x.Quest.IsMet(x.Row))
            .Select(x => x.Quest);

    private static IEnumerable<Quest> Offered(Client client, uint npcID) =>
        Kernel.Quests.All.Where(q => q.Giver == npcID && Questing.CannotAccept(client, q) == null);

    // A dialog line is a length-prefixed string, so long text goes in several
    public static IEnumerable<string> Split(string text)
    {
        if (string.IsNullOrEmpty(text))
            yield break;
        int at = 0;
        while (text.Length - at > Line)
        {
            int cut = text.LastIndexOf(' ', at + Line, Line);
            if (cut <= at)
                cut = at + Line;
            yield return text[at..cut];
            at = cut;
            while (at < text.Length && text[at] == ' ')
                at++;
        }
        if (at < text.Length)
            yield return text[at..];
    }
}
