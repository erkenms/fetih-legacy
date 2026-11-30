namespace Fetih.Game.Npcs;

// The seven sub-class masters in the JobCenter (map 1004), matching SubProfessionInfo.ini.
// Each teaches their sub-class after level 70 for its required items, promotes phases 2..9,
// and lets the player switch their active sub-class.
public static class SubClassMasters
{
    public const uint LeadPerformerID = 7776, LeadApothecaryID = 7777, LeadMartialArtistID = 7778,
        LeadWarlockID = 7779, LeadSageID = 7780, LeadChiMasterID = 7781, WranglerID = 8616;

    public static readonly uint[] AllIDs = {
        LeadPerformerID, LeadApothecaryID, LeadMartialArtistID,
        LeadWarlockID, LeadSageID, LeadChiMasterID, WranglerID,
    };

    private const byte Join = 1, Promote = 2, Activate = 3;

    public static async Task TalkAsync(NpcTalk talk)
    {
        if (!Kernel.SubClasses.TryGetByNpc(talk.Npc.NpcID, out var def))
        {
            await SayAsync(talk, "Alt sınıflar şu an kullanılamıyor.");
            return;
        }

        if (talk.Option == Join)
        {
            string reason = await SubClasses.LearnAsync(talk.Client, def.Id);
            if (reason == null)
            {
                await SayAsync(talk, $"Tebrikler! {def.Title} alt sınıfına Evre 1'den katıldın.");
                return;
            }
            await SayAsync(talk, ExplainLearnFailure(def, reason));
            return;
        }

        if (talk.Option == Promote)
        {
            string reason = await SubClasses.PromoteAsync(talk.Client, def.Id);
            if (reason == null)
            {
                talk.Client.SubClasses.TryGet(def.Id, out var updated);
                await SayAsync(talk, $"Tebrikler! Evre {updated?.Phase ?? 1} {def.Title} oldun.");
                return;
            }
            await SayAsync(talk, ExplainPromoteFailure(talk.Client, def, reason));
            return;
        }

        if (talk.Option == Activate)
        {
            string reason = await SubClasses.ActivateAsync(talk.Client, def.Id);
            await SayAsync(talk, reason == null
                ? $"{def.Title} alt sınıfını etkinleştirdin."
                : $"Henüz {def.Title} alt sınıfına katılmadın.");
            return;
        }

        await GreetAsync(talk, def);
    }

    private static Task GreetAsync(NpcTalk talk, SubClassDefinition def)
    {
        var client = talk.Client;
        if (!client.SubClasses.TryGet(def.Id, out var entry))
        {
            var p1 = def.Phase(1);
            var req = SubClassTable.LearnItemOf(def.Id);
            string items = req == null ? "" : $" ve {req.Count} {req.ItemName} getir";
            return talk
                .Text($"Hoş geldin! {def.Title} alt sınıfına katılmak için seviye {p1?.RequiredLevel ?? 70}'e ulaş{items}.")
                .Choice($"{def.Title} alt sınıfına katıl.", Join)
                .Choice("Şimdi değil.", MsgTaskDialog.NoOption)
                .ShowAsync();
        }

        bool isActive = client.Character.ActiveSubClass == (byte)def.Id;
        if (entry.Phase >= SubClassTable.MaxPhase)
        {
            talk.Text($"Evre {entry.Phase} {def.Title} oldun (Seviye {entry.Level}), en yüksek evre bu.");
            if (!isActive)
                talk.Choice($"{def.Title} alt sınıfını etkinleştir.", Activate);
            return talk.Choice("Anlıyorum.", MsgTaskDialog.NoOption).ShowAsync();
        }

        var next = def.Phase((byte)(entry.Phase + 1));
        talk.Text($"Evre {entry.Phase} {def.Title} oldun (Seviye {entry.Level}). {DescribePhaseRequirement(next)}");
        talk.Choice($"Evre {entry.Phase + 1}'e terfi et.", Promote);
        if (!isActive)
            talk.Choice($"{def.Title} alt sınıfını etkinleştir.", Activate);
        return talk.Choice("Şimdi değil.", MsgTaskDialog.NoOption).ShowAsync();
    }

    private static string ExplainLearnFailure(SubClassDefinition def, string reason)
    {
        var p1 = def.Phase(1);
        var req = SubClassTable.LearnItemOf(def.Id);
        return reason switch
        {
            "already_learned" => $"Zaten {def.Title} alt sınıfına katıldın.",
            "level" => $"{def.Title} alt sınıfına katılmadan önce seviye {p1?.RequiredLevel ?? 70}'e ulaşmalısın.",
            "rebirths" => $"{def.Title} alt sınıfına katılmadan önce {p1?.RequiredRebirths ?? 0} İntibah gerekir.",
            "no_item" when req != null => $"{def.Title} alt sınıfına katılmak için bana {req.Count} {req.ItemName} getir.",
            _ => $"{def.Title} alt sınıfına katılma şartlarını henüz karşılamıyorsun.",
        };
    }

    private static string ExplainPromoteFailure(Client client, SubClassDefinition def, string reason)
    {
        if (reason == "not_learned")
            return $"Henüz {def.Title} alt sınıfına katılmadın.";
        if (reason == "max_phase")
            return $"Zaten {def.Title} alt sınıfının en yüksek evresine ulaştın.";
        if (client.SubClasses.TryGet(def.Id, out var entry) &&
            def.Phase((byte)(entry.Phase + 1)) is { } next)
            return DescribePhaseRequirement(next);
        return $"{def.Title} alt sınıfının sonraki evresinin şartlarını karşılamıyorsun.";
    }

    private static string DescribePhaseRequirement(SubClassPhaseInfo next)
    {
        if (next == null)
            return string.Empty;
        string rebirths = next.RequiredRebirths switch
        {
            1 => " (bir kez İntibah)",
            >= 2 => $" ({next.RequiredRebirths} kez İntibah)",
            _ => string.Empty,
        };
        return $"Evre {next.Phase} için seviye {next.RequiredLevel}{rebirths} ve Alt Sınıf Seviyesi {next.RequiredSubLevel} gerekir.";
    }

    private static Task SayAsync(NpcTalk talk, string text) => talk
        .Text(text)
        .Choice("Anlıyorum.", MsgTaskDialog.NoOption)
        .ShowAsync();
}
