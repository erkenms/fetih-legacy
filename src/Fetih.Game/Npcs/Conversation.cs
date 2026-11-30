namespace Fetih.Game.Npcs;

using Fetih.Game.Quests;

// What a character or quest NPC says before its own dialog: a greeting (or what a talk step
// says), the quests it gives, has open or can finish, the small talk that fits the player's
// progress, then its old service. Each option's action is kept until the player answers.
public static class Conversation
{
    private const int Line = 200;

    private enum State { Offered, Open, Ready }

    // Opening the dialog; false when the NPC goes straight to its own dialog
    public static async Task<bool> OpenAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var npc = talk.Npc;
        client.Conversation = null;
        var character = Kernel.Characters.Find(npc.NpcID);
        var said = await Questing.TalkedToAsync(client, npc.NpcID);
        var quests = Listed(client, npc.NpcID);
        var smallTalk = character?.Talk.Where(t => Fits(client, t)).ToList() ?? new List<SmallTalk>();
        bool service = Dialogs.HasOwn(npc);
        if (said.Count == 0 && quests.Count == 0 && (character == null || smallTalk.Count == 0 && service))
            return false;

        if (said.Count > 0)
            foreach (var step in said)
                Say(talk, step.Say ?? Lines.TalkDone);
        else
            Say(talk, character == null ? Lines.Greeting : character.Greetings[Random.Shared.Next(character.Greetings.Count)]);

        var options = new Dictionary<byte, Func<NpcTalk, Task>>();
        void Option(string text, Func<NpcTalk, Task> act)
        {
            byte number = (byte)(options.Count + 1);
            options[number] = act;
            talk.Choice(text, number);
        }
        foreach (var (quest, state) in quests)
            Option(state switch
            {
                State.Ready => Lines.Ready(quest),
                State.Open => Lines.Open(quest),
                _ => Lines.Offered(quest),
            }, state switch
            {
                State.Ready => t => FinishAsync(t, quest),
                State.Open => t => ShowAsync(t, quest.Progress ?? Lines.Progress, back: true),
                _ => t => OfferAsync(t, quest),
            });
        foreach (var t in smallTalk)
            Option(t.Ask, next => ShowAsync(next, t.Answer, back: true));
        if (service)
            Option(Kernel.Shops.Find(npc.NpcID) != null ? Lines.Shop :
                npc.Role == Npc.StorageRole ? Lines.Storage : Lines.Service, null);
        await End(talk, character).ShowAsync();
        client.Conversation = options;
        return true;
    }

    // An answer to a Conversation page; false hands it to the NPC's own dialog
    public static async Task<bool> AnswerAsync(NpcTalk talk)
    {
        var options = talk.Client.Conversation;
        talk.Client.Conversation = null;
        if (options == null || !options.TryGetValue(talk.Option, out var act))
            return options != null;
        if (act == null)
            return false;
        await act(talk);
        return true;
    }

    private static async Task OfferAsync(NpcTalk talk, Quest quest)
    {
        foreach (var part in Split(quest.Text ?? quest.Summary))
            talk.Text(part);
        talk.Choice(Lines.Accept, 1).Choice(Lines.NotNow, MsgTaskDialog.NoOption);
        await End(talk, null, goodbye: false).ShowAsync();
        talk.Client.Conversation = new()
        {
            [1] = async t =>
            {
                if (await Questing.AcceptAsync(t.Client, quest.ID))
                    await ShowAsync(t, Lines.Accepted, back: false);
            },
        };
    }

    private static async Task FinishAsync(NpcTalk talk, Quest quest)
    {
        if (await Questing.CompleteAsync(talk.Client, quest.ID))
            await ShowAsync(talk, quest.Done ?? Lines.Done, back: true);
    }

    // A few lines, then back to the NPC's first page or goodbye
    private static async Task ShowAsync(NpcTalk talk, string text, bool back)
    {
        foreach (var part in Split(text))
            talk.Text(part);
        if (back)
            talk.Choice(Lines.Back, 1);
        await End(talk, Kernel.Characters.Find(talk.Npc.NpcID)).ShowAsync();
        if (back)
            talk.Client.Conversation = new() { [1] = t => Dialogs.ReopenAsync(t.Client, t.Npc.NpcID) };
    }

    private static NpcTalk End(NpcTalk talk, NpcCharacter character, bool goodbye = true)
    {
        if (goodbye)
            talk.Choice(Lines.Goodbye, MsgTaskDialog.NoOption);
        return talk.Face((character ?? Kernel.Characters.Find(talk.Npc.NpcID))?.Face ?? 0);
    }

    private static void Say(NpcTalk talk, string text)
    {
        foreach (var part in Split(text))
            talk.Text(part);
    }

    private static bool Fits(Client client, SmallTalk t) =>
        (t.After == 0 || client.Quests.Status(t.After) == QuestStatus.Completed) &&
        (t.Until == 0 || client.Quests.Status(t.Until) != QuestStatus.Completed);

    // The NPC's quests: ready to finish, open, then offered
    private static List<(Quest Quest, State State)> Listed(Client client, uint npcID)
    {
        var listed = new List<(Quest, State)>();
        foreach (var row in client.Quests.Accepted)
        {
            var quest = Kernel.Quests.Find(row.TaskID);
            if (quest == null)
                continue;
            if (quest.Finisher == npcID && Questing.IsMet(client, quest, row))
                listed.Add((quest, State.Ready));
            else if (quest.Finisher == npcID || quest.Giver == npcID)
                listed.Add((quest, State.Open));
        }
        listed.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        listed.AddRange(Kernel.Quests.All
            .Where(q => q.Giver == npcID && Questing.CannotAccept(client, q) == null)
            .Select(q => (q, State.Offered)));
        return listed;
    }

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
