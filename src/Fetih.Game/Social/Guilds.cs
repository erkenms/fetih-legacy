namespace Fetih.Game.Social;

using System.Globalization;
using static Fetih.Game.Packets.MsgSyndicate;

// Guilds stay in memory from startup and every change is written through to the
// database. Changes come from several players' packets, so they run one at a time
// under the gate, packets to other players included.
public static partial class Guilds
{
    public const byte CreateLevel = 90;
    public const uint CreateCost = 1_000_000;
    public const uint CreateFund = 500_000;
    public const int MaxAnnouncement = 127;
    public const int MaxNameLength = 15;

    public sealed record Membership(Guild Guild, GuildMember Member);

    private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
    private static readonly ConcurrentDictionary<uint, Guild> ById = new ConcurrentDictionary<uint, Guild>();
    private static readonly ConcurrentDictionary<uint, Membership> ByMember =
        new ConcurrentDictionary<uint, Membership>();
    private static readonly ConcurrentDictionary<uint, uint> ByInscribedItem =
        new ConcurrentDictionary<uint, uint>();

    // Guild asking for an alliance → the guild asked
    private static readonly Dictionary<uint, uint> AllyRequests = new Dictionary<uint, uint>();

    public static int Count => ById.Count;

    // Work on a guild's funds from outside this class, one change at a time like the rest
    public static async Task<T> ChangeAsync<T>(Func<Task<T>> work)
    {
        await Gate.WaitAsync();
        try { return await work(); }
        finally { Gate.Release(); }
    }

    public static Guild Find(uint guildID) =>
        ById.TryGetValue(guildID, out var guild) ? guild : null;

    public static Membership Of(uint characterID) =>
        ByMember.TryGetValue(characterID, out var membership) ? membership : null;

    public static bool IsInscribed(uint itemID) => ByInscribedItem.ContainsKey(itemID);

    public static uint ArsenalSyndicateOf(uint itemID) =>
        ByInscribedItem.TryGetValue(itemID, out var guildID) ? guildID : 0u;

    public static uint BattlePowerOf(uint characterID) =>
        ByMember.TryGetValue(characterID, out var membership)
            ? ArsenalConfig.SharedBattlePower(membership.Guild.Arsenal.TotalBattlePower, membership.Member.Rank)
            : 0u;

    public static async Task LoadAsync()
    {
        var (guilds, members, relations, poles, totems) = await GuildsRepository.LoadAsync();
        foreach (var row in guilds)
            ById[row.SyndicateID] = Guild.FromRow(row);
        foreach (var row in members)
        {
            if (!ById.TryGetValue(row.Member.SyndicateID, out var guild))
                continue;
            var member = new GuildMember(row.Member.CharacterID, row.Name, row.Level,
                (GuildRank)row.Member.Rank, row.Member.Joined)
            {
                SilverDonation = row.Member.SilverDonation,
                ConquerPointsDonation = row.Member.ConquerPointsDonation,
            };
            guild.Members[member.CharacterID] = member;
            ByMember[member.CharacterID] = new Membership(guild, member);
        }
        foreach (var row in relations)
        {
            if (!ById.TryGetValue(row.SyndicateID, out var guild) || !ById.ContainsKey(row.TargetID))
                continue;
            (row.Kind == Guild.RelationAlly ? guild.Allies : guild.Enemies).Add(row.TargetID);
        }
        foreach (var row in poles)
        {
            if (!ById.TryGetValue(row.SyndicateID, out var guild) || row.Type >= ArsenalConfig.PoleCount)
                continue;
            guild.Arsenal.Unlock((TotemPoleType)row.Type, row.Enhancement, row.EnhancementExpiration);
        }
        foreach (var row in totems)
        {
            if (!ById.TryGetValue(row.Totem.SyndicateID, out var guild) || row.Totem.Type >= ArsenalConfig.PoleCount)
                continue;
            var poleType = (TotemPoleType)row.Totem.Type;
            var pole = guild.Arsenal.Get(poleType);
            if (pole == null)
                continue;
            pole.Items[row.Totem.ItemID] = new TotemEntry(
                row.Totem.ItemID, row.Totem.CharacterID, row.OwnerName, poleType,
                row.TypeID, row.Plus, row.Gem1, row.Gem2);
            ByInscribedItem[row.Totem.ItemID] = guild.ID;
        }
        uint today = Guild.Today;
        foreach (var guild in ById.Values)
        {
            guild.Arsenal.Recalculate(Kernel.ArsenalConfig, today, guild.Members);
            guild.Level = guild.Arsenal.GuildLevel;
        }
    }

    public static async Task RenameAsync(uint characterID, string name)
    {
        await Gate.WaitAsync();
        try
        {
            if (ByMember.TryGetValue(characterID, out var membership))
                membership.Member.Name = name;
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task HandleAsync(Client client, MsgSyndicate msg)
    {
        if (client.Character == null)
            return;
        await Gate.WaitAsync();
        try
        {
            switch (msg.Action)
            {
                case SyndicateAction.ApplyJoin: await ApplyJoinAsync(client, msg.Data); break;
                case SyndicateAction.InviteJoin: await InviteJoinAsync(client, msg.Data); break;
                case SyndicateAction.Leave: await LeaveAsync(client); break;
                case SyndicateAction.QueryName: await SendNameAsync(client, msg.Data); break;
                case SyndicateAction.Ally: await AllyAsync(client, ById.Values.FirstOrDefault(g => Named(g, msg.Text))); break;
                case SyndicateAction.AllyRequest:
                    await AllyAsync(client, ById.GetValueOrDefault(msg.Data) ??
                        ById.Values.FirstOrDefault(g => Named(g, msg.Text)));
                    break;
                case SyndicateAction.Unally: await UnallyAsync(client, msg.Text); break;
                case SyndicateAction.Enemy: await EnemyAsync(client, msg.Text); break;
                case SyndicateAction.Unenemy: await UnenemyAsync(client, msg.Text); break;
                case SyndicateAction.DonateSilver: await DonateAsync(client, msg.Data, conquerPoints: false); break;
                case SyndicateAction.DonateConquerPoints: await DonateAsync(client, msg.Data, conquerPoints: true); break;
                case SyndicateAction.QueryAttribute: await SendInfoAsync(client); break;
                case SyndicateAction.SetRequirements: await SetRequirementsAsync(client, msg); break;
                case SyndicateAction.Announce: await AnnounceAsync(client, msg.Text); break;
                case SyndicateAction.Promote: await SetRankAsync(client, msg.Text, GuildRank.DeputyLeader); break;
                case SyndicateAction.Discharge: await SetRankAsync(client, msg.Text, GuildRank.Member); break;
                case SyndicateAction.PromotionList: await SendPromotionListAsync(client); break;
                default:
                    LogEvents.For(typeof(Guilds), LogEvents.PacketUnhandled).Warning(
                        "Unhandled packet {PacketType} action {Action} ({Length} bytes): {Hex}",
                        msg.Type, msg.Action, msg.Length, Convert.ToHexString(msg.Encode()));
                    break;
            }
        }
        finally { Gate.Release(); }
    }

    // Login step 97: the player's guild, its announcement, allies and enemies
    public static async Task LoginAsync(Client client)
    {
        await Gate.WaitAsync();
        try
        {
            if (Of(client.ID) is Membership membership)
            {
                membership.Member.Name = client.Character.Name;
                membership.Member.Level = client.Character.Level;
                foreach (var pole in membership.Guild.Arsenal.Poles.Values)
                    foreach (var entry in pole.Items.Values)
                        if (entry.CharacterID == client.ID)
                            entry.OwnerName = client.Character.Name;
            }
            await SendInfoAsync(client);
            if (Of(client.ID) is Membership m)
            {
                uint bp = ArsenalConfig.SharedBattlePower(m.Guild.Arsenal.TotalBattlePower, m.Member.Rank);
                await client.SendAsync(new MsgUserAttrib(client.ID, MsgUserAttrib.AttributeType.GuildBattlePower, bp));
            }
        }
        finally { Gate.Release(); }
    }

    public static async Task SendMembersAsync(Client client, uint startIndex)
    {
        await Gate.WaitAsync();
        try
        {
            var guild = Of(client.ID)?.Guild;
            if (guild == null)
                return;
            var page = new MsgSynMemberList { StartIndex = startIndex };
            foreach (var member in guild.Members.Values
                .Select(m => (Member: m, Online: Online(m.CharacterID)))
                .OrderByDescending(x => x.Member.Rank)
                .ThenByDescending(x => x.Online != null)
                .ThenBy(x => x.Member.Name, StringComparer.OrdinalIgnoreCase)
                .Skip((int)startIndex).Take(MsgSynMemberList.PageSize))
            {
                if (member.Online?.Character != null)
                    member.Member.Level = member.Online.Character.Level;
                page.Members.Add((member.Member, member.Online != null));
            }
            await client.SendAsync(page);
        }
        finally { Gate.Release(); }
    }

    public static Task SendDonationsAsync(Client client) =>
        client.SendAsync(new MsgSynpOffer(Of(client.ID)?.Member));

    public static async Task SendDonationRankingAsync(
        Client client, MsgFactionRankInfo.FactionRankType rankType, byte pageIndex)
    {
        if ((byte)rankType >= MsgFactionRankInfo.MaxRankTypes)
            return;
        await Gate.WaitAsync();
        try
        {
            var guild = Of(client.ID)?.Guild;
            if (guild == null)
                return;
            var ranked = guild.Members.Values
                .OrderByDescending(m => DonationFor(m, rankType))
                .ThenByDescending(m => m.TotalDonation)
                .ThenByDescending(m => m.Rank)
                .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            int start = pageIndex * MsgFactionRankInfo.PageSize;
            var reply = new MsgFactionRankInfo
            {
                RankType = rankType,
                PageIndex = pageIndex,
                MaxRankSize = (ushort)Math.Min(ranked.Count, ushort.MaxValue),
            };
            for (int i = 0; i < MsgFactionRankInfo.PageSize && start + i < ranked.Count; i++)
            {
                var member = ranked[start + i];
                reply.Entries.Add((member, (uint)(start + i)));
                if (Flowers.FlowerRanking.Of(member.CharacterID) is { } flowers)
                    reply.Flowers[member.CharacterID] = flowers;
            }
            await client.SendAsync(reply);
        }
        finally { Gate.Release(); }
    }

    private static uint DonationFor(GuildMember member, MsgFactionRankInfo.FactionRankType rankType) => rankType switch
    {
        MsgFactionRankInfo.FactionRankType.Silver => member.SilverDonation,
        MsgFactionRankInfo.FactionRankType.ConquerPoints => member.ConquerPointsDonation,
        MsgFactionRankInfo.FactionRankType.Arsenal => member.ArsenalDonation,
        MsgFactionRankInfo.FactionRankType.Total => member.TotalDonation,
        MsgFactionRankInfo.FactionRankType.Rose => FlowerTotal(member, Flowers.FlowerKind.RedRose),
        MsgFactionRankInfo.FactionRankType.Orchid => FlowerTotal(member, Flowers.FlowerKind.Orchid),
        MsgFactionRankInfo.FactionRankType.Lily => FlowerTotal(member, Flowers.FlowerKind.Lily),
        MsgFactionRankInfo.FactionRankType.Tulip => FlowerTotal(member, Flowers.FlowerKind.Tulip),
        _ => 0u,
    };

    private static uint FlowerTotal(GuildMember member, Flowers.FlowerKind kind) =>
        Flowers.FlowerRanking.Of(member.CharacterID)?.TotalOf(kind) ?? 0;

    public static List<Client> OthersOf(Client client)
    {
        var guild = Of(client.ID)?.Guild;
        if (guild == null)
            return new List<Client>();
        return ByMember.Values.Where(m => m.Guild == guild && m.Member.CharacterID != client.ID)
            .Select(m => Online(m.Member.CharacterID)).Where(c => c != null).ToList();
    }


    // The guild window for the player: which guild, the attributes, the announcement,
    // allies and enemies; just the empty attributes without a guild
    private static async Task SendInfoAsync(Client client)
    {
        var membership = Of(client.ID);
        if (membership == null)
        {
            await client.SendAsync(new MsgSyndicateAttributeInfo(null, null));
            return;
        }
        var guild = membership.Guild;
        await client.SendAsync(new MsgSyndicate(SyndicateAction.SetSyndicate, guild.ID));
        await client.SendAsync(new MsgSyndicateAttributeInfo(guild, membership.Member));
        await client.SendAsync(new MsgSyndicate(SyndicateAction.Announce, guild.AnnouncementDate, guild.Announcement));
        foreach (var id in guild.Allies)
            if (ById.TryGetValue(id, out var ally))
                await client.SendAsync(RelationEntry(MsgName.NameAction.SetAlly, ally));
        foreach (var id in guild.Enemies)
            if (ById.TryGetValue(id, out var enemy))
                await client.SendAsync(RelationEntry(MsgName.NameAction.SetEnemy, enemy));
    }

    private static async Task RefreshAsync(Client client)
    {
        await SendInfoAsync(client);
        await Movement.SendToViewAsync(client, new MsgPlayer(client));
    }

    private static MsgName RelationEntry(MsgName.NameAction action, Guild guild) => new MsgName
    {
        Action = action,
        Data = guild.ID,
        Strings = new List<string> { guild.Summary },
    };

    private static string CheckRequirements(Guild guild, Client client)
    {
        var character = client.Character;
        return
            character.Level < guild.RequiredLevel ? "level" :
            character.Rebirths < guild.RequiredRebirths ? "rebirths" :
            (guild.RequiredProfessions & Guild.ProfessionBit(character.CurrentClass)) != 0 ? "profession" :
            null;
    }

    private static Task NoticeRejectAsync(Client client, string reason, Guild guild) => reason switch
    {
        "in_guild" => Talk.NoticeAsync(client, "Zaten bir loncadasın."),
        "not_recruiter" => Talk.NoticeAsync(client, "Bir loncaya katılmak için lonca liderine ya da lider yardımcısına sor."),
        "level" => Talk.NoticeAsync(client, $"{guild.Name} loncasına katılmak için seviye {guild.RequiredLevel} olmalısın."),
        "rebirths" => Talk.NoticeAsync(client, $"{guild.Name} loncasına katılmak için {guild.RequiredRebirths} kez İntibah yapmış olmalısın."),
        "profession" => Talk.NoticeAsync(client, $"{guild.Name} loncası senin sınıfını kabul etmiyor."),
        _ => Task.CompletedTask,
    };

    // Guild names: like character names but shorter allowed, and no spaces, which would
    // split the name where the client reads it
    public static string CheckName(string name) =>
        name.Length < 2 || name.Length > MaxNameLength || !name.All(c => c > ' ' && c < 0x7F) ||
        name.Contains("[GM]", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("[PM]", StringComparison.OrdinalIgnoreCase)
            ? "invalid_name" : null;

    private static Guild LedBy(Client client) =>
        Of(client.ID) is Membership m && m.Member.Rank == GuildRank.Leader ? m.Guild : null;

    private static bool Named(Guild guild, string name) =>
        string.Equals(guild.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static Client Online(uint characterID) =>
        Kernel.Players.TryGet(characterID, out var player) && player.Character != null ? player : null;

    private static uint Add(uint value, uint amount) => (uint)Math.Min((ulong)value + amount, uint.MaxValue);

    private static async Task BroadcastAsync(Guild guild, IPacket packet)
    {
        foreach (var id in guild.Members.Keys)
            if (Online(id) is Client player)
                await player.SendAsync(packet);
    }

    private static async Task NotifyAsync(Guild guild, string text)
    {
        foreach (var id in guild.Members.Keys)
            if (Online(id) is Client player)
                await player.SendAsync(new MsgTalk(player.ID, MsgTalk.TalkChannel.Guild, text));
    }

    private static void LogRelation(Client client, Guild guild, Guild target, string kind) =>
        LogEvents.For(typeof(Guilds), LogEvents.GuildRelation).Information(
            "{Name} set {Kind} between guild {Guild} and {Target} (guilds {GuildId} and {TargetId})",
            client.Character.Name, kind, guild.Name, target.Name, guild.ID, target.ID);

    private static void LogRank(Client client, Guild guild, GuildMember target, string kind) =>
        LogEvents.For(typeof(Guilds), LogEvents.GuildRank).Information(
            "{Name} made {Member} {Rank} in guild {Guild} (guild {GuildId}, {Kind})",
            client.Character.Name, target.Name, target.Rank.ToString(), guild.Name, guild.ID, kind);

    private static void Reject(Client client, string kind, string target, string reason) =>
        LogEvents.For(typeof(Guilds), LogEvents.GuildRejected).Warning(
            "{Name} can't {Kind} {Target}: {Reason}", client.Character?.Name, kind, target, reason);

}
