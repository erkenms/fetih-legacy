namespace Fetih.Game.Npcs;

using Fetih.Game.Quests;

// What a character (data/characters.json) says before its own dialog: what its talk steps
// say, or a greeting for the situation; its quests (new, open or ready); the small talk
// that fits the player's progress; then its old service. Every NPC line is from data.
// Each option's action is kept until the player answers.
public static class Conversation
{
    private const int Line = 200;

    private enum State { Open, Offered, Ready }

    // Opening the dialog; false when the NPC goes straight to its own dialog
    public static async Task<bool> OpenAsync(NpcTalk talk)
    {
        var client = talk.Client;
        var npc = talk.Npc;
        client.Conversation = null;
        var character = Kernel.Characters.Find(npc.NpcID);
        if (character == null)
            return false;
        var said = (await Questing.TalkedToAsync(client, npc.NpcID)).Where(s => s.Say != null).ToList();
        var quests = Listed(client, npc.NpcID);
        var smallTalk = character.Talk.Where(t => Fits(client, t)).ToList();
        bool service = Dialogs.HasOwn(npc);
        bool first = await Questing.MeetAsync(client, npc.NpcID);
        if (!first && said.Count == 0 && quests.Count == 0 && smallTalk.Count == 0 && service)
            return false;

        if (said.Count > 0)
            foreach (var step in said)
                Say(talk, step.Say);
        else
            Say(talk, Lines.Pick(
                first ? character.Greetings.First :
                quests.Any(q => q.State == State.Ready) ? character.Greetings.Open :
                quests.Any(q => q.State == State.Offered) ? character.Greetings.Offer :
                quests.Any(q => q.State == State.Open) ? character.Greetings.Open :
                character.Greetings.Idle));

        var options = new Dictionary<byte, Func<NpcTalk, Task>>();
        void Option(string text, Func<NpcTalk, Task> act)
        {
            byte number = (byte)(options.Count + 1);
            options[number] = act;
            talk.Choice(text, number);
        }
        foreach (var (quest, state) in quests)
            Option(Label(quest, state), ActionFor(quest, state));
        foreach (var t in smallTalk)
            Option(t.Ask, next => ShowAsync(next, t.Answer, back: true));
        if (service)
            Option(Kernel.Shops.Find(npc.NpcID) != null ? Lines.Shop :
                npc.Role == Npc.StorageRole ? Lines.Storage : Lines.Service, null);
        await End(talk).ShowAsync();
        client.Conversation = options;
        return true;
    }

    private static string Label(Quest quest, State state) => state switch
    {
        State.Ready => Lines.Ready(quest),
        State.Open => Lines.Open(quest),
        _ => Lines.Offered(quest),
    };

    private static Func<NpcTalk, Task> ActionFor(Quest quest, State state) => state switch
    {
        State.Ready => t => FinishAsync(t, quest),
        State.Open => t => ShowAsync(t, quest.Progress, back: true),
        _ => t => OfferAsync(t, quest),
    };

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
        Say(talk, quest.Text);
        talk.Choice(Lines.Pick(Lines.Accept), 1).Choice(Lines.Pick(Lines.Later), MsgTaskDialog.NoOption);
        await End(talk, goodbye: false).ShowAsync();
        talk.Client.Conversation = new()
        {
            [1] = async t =>
            {
                if (await Questing.AcceptAsync(t.Client, quest.ID))
                    await AfterQuestAsync(t, quest.Accept, justFinished: 0, closing: Lines.Pick(Lines.OnMyWay));
            },
        };
    }

    private static async Task FinishAsync(NpcTalk talk, Quest quest)
    {
        if (await Questing.CompleteAsync(talk.Client, quest.ID))
            await AfterQuestAsync(talk, quest.Done, justFinished: quest.ID, closing: Lines.Pick(Lines.Goodbye));
    }

    // After accepting or turning in a quest: chain straight into any ready or newly offered
    // quest on this NPC, and skip "Back" when the NPC has nothing else left to say or do
    private static async Task AfterQuestAsync(NpcTalk talk, string text, uint justFinished, string closing)
    {
        var client = talk.Client;
        var npc = talk.Npc;
        var character = Kernel.Characters.Find(npc.NpcID);
        Say(talk, text);

        var remaining = Listed(client, npc.NpcID);
        var actionable = remaining
            .Where(q => q.State is State.Ready or State.Offered)
            .OrderByDescending(q => justFinished != 0 && q.Quest.After.Contains(justFinished))
            .ThenByDescending(q => q.State)
            .ToList();

        var options = new Dictionary<byte, Func<NpcTalk, Task>>();
        void Option(string label, Func<NpcTalk, Task> act)
        {
            byte number = (byte)(options.Count + 1);
            options[number] = act;
            talk.Choice(label, number);
        }
        foreach (var (q, state) in actionable)
            Option(Label(q, state), ActionFor(q, state));

        bool hasMore = remaining.Any(q => q.State == State.Open) ||
            (character?.Talk.Any(t => Fits(client, t)) ?? false) ||
            Dialogs.HasOwn(npc);
        if (hasMore && justFinished != 0)
            Option(Lines.Pick(Lines.Back), t => Dialogs.ReopenAsync(t.Client, t.Npc.NpcID));

        talk.Choice(closing, MsgTaskDialog.NoOption);
        await End(talk, goodbye: false).ShowAsync();
        client.Conversation = options.Count > 0 ? options : null;
    }

    // A few lines, then back to the NPC's first page or goodbye
    private static async Task ShowAsync(NpcTalk talk, string text, bool back)
    {
        Say(talk, text);
        if (back)
            talk.Choice(Lines.Pick(Lines.Back), 1);
        await End(talk).ShowAsync();
        if (back)
            talk.Client.Conversation = new() { [1] = t => Dialogs.ReopenAsync(t.Client, t.Npc.NpcID) };
    }

    private static NpcTalk End(NpcTalk talk, bool goodbye = true)
    {
        if (goodbye)
            talk.Choice(Lines.Pick(Lines.Goodbye), MsgTaskDialog.NoOption);
        return talk.Face(Kernel.Characters.Find(talk.Npc.NpcID)?.Face ?? 0);
    }

    private static void Say(NpcTalk talk, string text)
    {
        foreach (var part in Split(text))
            talk.Text(part);
    }

    private static bool Fits(Client client, SmallTalk t) =>
        (t.After == 0 || client.Quests.Status(t.After) == QuestStatus.Completed) &&
        (t.Until == 0 || client.Quests.Status(t.Until) != QuestStatus.Completed);

    // The NPC's quests: ready to turn in, newly offered, then open reminders (never cluttering
    // the old giver once the quest is already met and waiting at a different finisher)
    private static List<(Quest Quest, State State)> Listed(Client client, uint npcID)
    {
        var listed = new List<(Quest, State)>();
        foreach (var row in client.Quests.Accepted)
        {
            var quest = Kernel.Quests.Find(row.TaskID);
            if (quest == null)
                continue;
            bool met = Questing.IsMet(client, quest, row);
            if (quest.Finisher == npcID && met)
                listed.Add((quest, State.Ready));
            else if (quest.Finisher == npcID || (quest.Giver == npcID && !met))
                listed.Add((quest, State.Open));
        }
        listed.AddRange(Kernel.Quests.All
            .Where(q => q.Giver == npcID && Questing.CannotAccept(client, q) == null)
            .Select(q => (q, State.Offered)));
        listed.Sort((a, b) => b.Item2.CompareTo(a.Item2));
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
