namespace Fetih.Game.Social;

using System.Globalization;
using static Fetih.Game.Packets.MsgSyndicate;

public static partial class Guilds
{
    public static async Task<string> CreateAsync(Client client, string name)
    {
        await Gate.WaitAsync();
        try
        {
            var character = client.Character;
            name = name?.Trim() ?? string.Empty;
            string reason =
                Of(client.ID) != null ? "in_guild" :
                character.Level < CreateLevel ? "level" :
                CheckName(name) ?? (ById.Values.Any(g => Named(g, name)) ? "name_taken" : null) ??
                (character.Silver < CreateCost ? "silver" : null);
            if (reason != null)
            {
                Reject(client, "create", name, reason);
                return reason;
            }
            if (!await Progress.ChangeSilverAsync(client, -CreateCost, "guild_create"))
            {
                Reject(client, "create", name, "silver");
                return "silver";
            }

            var guild = new Guild(0, name) { LeaderID = client.ID, Fund = CreateFund, Created = Guild.Today };
            var leader = new GuildMember(client.ID, character.Name, character.Level, GuildRank.Leader, Guild.Today);
            uint id;
            try { id = await GuildsRepository.CreateAsync(guild.ToRow(), leader.ToRow(0)); }
            catch (Exception e)
            {
                await Progress.ChangeSilverAsync(client, CreateCost, "guild_create_refund");
                LogEvents.For(typeof(Guilds), LogEvents.GuildRejected).Error(e,
                    "{Name} can't create guild {Guild}: {Reason}", character.Name, name, "database");
                return "name_taken";
            }

            guild = new Guild(id, name) { LeaderID = client.ID, Fund = CreateFund, Created = guild.Created };
            guild.Members[client.ID] = leader;
            ById[id] = guild;
            ByMember[client.ID] = new Membership(guild, leader);
            await SendInfoAsync(client);
            await Movement.SendToViewAsync(client, new MsgPlayer(client));
            var text = $"Congratulations! {character.Name} has set up the guild {name}.";
            foreach (var player in Kernel.Players.Values.Where(p => p.Character != null))
                await player.SendAsync(new MsgTalk(player.ID, MsgTalk.TalkChannel.System, text));
            LogEvents.For(typeof(Guilds), LogEvents.GuildCreated).Information(
                "{Name} created guild {Guild} (guild {GuildId}, fund {Fund})",
                character.Name, name, id, CreateFund);
            return null;
        }
        finally { Gate.Release(); }
    }

    public static async Task<string> DisbandAsync(Client client)
    {
        await Gate.WaitAsync();
        try
        {
            var membership = Of(client.ID);
            if (membership?.Member.Rank != GuildRank.Leader)
            {
                Reject(client, "disband", membership?.Guild.Name, "not_leader");
                return "not_leader";
            }
            await DisbandLockedAsync(membership.Guild, client.Character.Name);
            return null;
        }
        finally { Gate.Release(); }
    }

    // A disband from the admin panel, whether the leader is online or not
    public static async Task<bool> DisbandAsync(uint guildID, string actor)
    {
        await Gate.WaitAsync();
        try
        {
            if (!ById.TryGetValue(guildID, out var guild))
                return false;
            await DisbandLockedAsync(guild, actor);
            return true;
        }
        finally { Gate.Release(); }
    }

    private static async Task DisbandLockedAsync(Guild guild, string actor)
    {
        var removedByOwner = new Dictionary<uint, List<(TotemPoleType Pole, uint ItemID)>>();
        foreach (var pole in guild.Arsenal.Poles.Values)
        {
            foreach (var entry in pole.Items.Values)
            {
                ByInscribedItem.TryRemove(entry.ItemID, out _);
                if (!removedByOwner.TryGetValue(entry.CharacterID, out var list))
                    removedByOwner[entry.CharacterID] = list = new List<(TotemPoleType, uint)>();
                list.Add((pole.Type, entry.ItemID));
            }
            pole.Items.Clear();
        }
        await GuildsRepository.DeleteAsync(guild.ID);
        ById.TryRemove(guild.ID, out _);
        GuildRewards.Forget(guild.ID);
        foreach (var other in ById.Values)
        {
            other.Allies.Remove(guild.ID);
            other.Enemies.Remove(guild.ID);
        }
        foreach (var id in AllyRequests.Where(r => r.Key == guild.ID || r.Value == guild.ID)
            .Select(r => r.Key).ToList())
            AllyRequests.Remove(id);
        foreach (var member in guild.Members.Values.ToList())
        {
            ByMember.TryRemove(member.CharacterID, out _);
            if (Online(member.CharacterID) is Client player)
            {
                if (removedByOwner.TryGetValue(member.CharacterID, out var removedItems))
                {
                    foreach (var (poleType, itemID) in removedItems)
                        await player.SendAsync(new MsgTotemPole
                        {
                            Action = MsgTotemPole.TotemPoleAction.Remove,
                            TotemType = (uint)poleType,
                            ItemID = itemID,
                        });
                }
                await player.SendAsync(new MsgUserAttrib(player.ID, MsgUserAttrib.AttributeType.GuildBattlePower, 0));
                await player.SendAsync(new MsgSyndicate(SyndicateAction.Disband, guild.ID));
                await RefreshAsync(player);
                await Talk.NoticeAsync(player, $"The guild {guild.Name} has been disbanded.");
            }
        }
        await GuildWar.OnGuildDisbandedAsync(guild.ID);
        LogEvents.For(typeof(Guilds), LogEvents.GuildDisbanded).Information(
            "{Name} disbanded guild {Guild} (guild {GuildId}, {MemberCount} members)",
            actor, guild.Name, guild.ID, guild.Members.Count);
    }

    public static async Task<string> TransferAsync(Client client, string name)
    {
        await Gate.WaitAsync();
        try
        {
            var membership = Of(client.ID);
            var guild = membership?.Guild;
            var target = guild?.Find(name?.Trim() ?? string.Empty);
            string reason =
                membership?.Member.Rank != GuildRank.Leader ? "not_leader" :
                target == null ? "not_member" :
                target.CharacterID == client.ID ? "self" :
                null;
            if (reason != null)
            {
                Reject(client, "transfer", name, reason);
                return reason;
            }

            membership.Member.Rank = GuildRank.Member;
            target.Rank = GuildRank.Leader;
            guild.LeaderID = target.CharacterID;
            await GuildsRepository.SaveMemberAsync(membership.Member.ToRow(guild.ID));
            await GuildsRepository.SaveMemberAsync(target.ToRow(guild.ID));
            await GuildsRepository.SaveAsync(guild.ToRow());
            await RefreshAsync(client);
            await client.SendAsync(new MsgUserAttrib(client.ID, MsgUserAttrib.AttributeType.GuildBattlePower,
                ArsenalConfig.SharedBattlePower(guild.Arsenal.TotalBattlePower, membership.Member.Rank)));
            if (Online(target.CharacterID) is Client player)
            {
                await RefreshAsync(player);
                await player.SendAsync(new MsgUserAttrib(player.ID, MsgUserAttrib.AttributeType.GuildBattlePower,
                    ArsenalConfig.SharedBattlePower(guild.Arsenal.TotalBattlePower, target.Rank)));
            }
            await NotifyAsync(guild, $"{client.Character.Name} has passed the leadership of the guild to {target.Name}.");
            LogRank(client, guild, target, "transfer");
            return null;
        }
        finally { Gate.Release(); }
    }

    // From the member list (MsgName GuildKick) with the member's name
    public static async Task KickAsync(Client client, string name)
    {
        if (client.Character == null)
            return;
        await Gate.WaitAsync();
        try
        {
            var membership = Of(client.ID);
            var target = membership?.Guild.Find(name ?? string.Empty);
            string reason =
                membership == null || membership.Member.Rank < GuildRank.DeputyLeader ? "not_authorized" :
                target == null ? "not_member" :
                target.Rank >= membership.Member.Rank ? "rank" :
                null;
            if (reason != null)
            {
                Reject(client, "kick", name, reason);
                if (reason == "rank")
                    await Talk.NoticeAsync(client, $"You can't expel {target.Name}.");
                return;
            }
            await RemoveAsync(membership.Guild, target, "kicked", client.Character.Name);
        }
        finally { Gate.Release(); }
    }

    private static async Task ApplyJoinAsync(Client client, uint recruiterID)
    {
        Kernel.Players.TryGet(recruiterID, out var recruiter);
        var membership = recruiter == null ? null : Of(recruiter.ID);
        string reason =
            Of(client.ID) != null ? "in_guild" :
            recruiter?.Character == null || recruiter == client ? "offline" :
            membership == null || membership.Member.Rank < GuildRank.DeputyLeader ? "not_recruiter" :
            CheckRequirements(membership.Guild, client);
        if (reason != null)
        {
            Reject(client, "apply", recruiterID.ToString(CultureInfo.InvariantCulture), reason);
            await NoticeRejectAsync(client, reason, membership?.Guild);
            return;
        }

        if (recruiter.GuildInvite == client.ID)
        {
            recruiter.GuildInvite = 0;
            await JoinAsync(client, membership.Guild, recruiter);
            return;
        }
        client.GuildApply = recruiter.ID;
        await recruiter.SendAsync(new MsgRelation(client.Character, recruiter.ID));
        await recruiter.SendAsync(new MsgSyndicate(SyndicateAction.ApplyJoin, client.ID));
    }

    private static async Task InviteJoinAsync(Client client, uint targetID)
    {
        var membership = Of(client.ID);
        Kernel.Players.TryGet(targetID, out var target);
        string reason =
            membership == null || membership.Member.Rank < GuildRank.DeputyLeader ? "not_recruiter" :
            target?.Character == null || target == client ? "offline" :
            Of(target.ID) != null ? "in_guild" :
            CheckRequirements(membership.Guild, target);
        if (reason != null)
        {
            Reject(client, "invite", targetID.ToString(CultureInfo.InvariantCulture), reason);
            if (reason == "in_guild")
                await Talk.NoticeAsync(client, $"{target.Character.Name} is already in a guild.");
            else if (reason is "level" or "rebirths" or "profession")
                await Talk.NoticeAsync(client, $"{target.Character.Name} doesn't meet the guild's requirements.");
            return;
        }

        if (target.GuildApply == client.ID)
        {
            target.GuildApply = 0;
            await JoinAsync(target, membership.Guild, client);
            return;
        }
        client.GuildInvite = target.ID;
        await target.SendAsync(new MsgRelation(client.Character, target.ID));
        await target.SendAsync(new MsgSyndicate(SyndicateAction.InviteJoin, client.ID));
    }

    private static async Task JoinAsync(Client client, Guild guild, Client recruiter)
    {
        var character = client.Character;
        var member = new GuildMember(client.ID, character.Name, character.Level, GuildRank.Member, Guild.Today);
        await GuildsRepository.SaveMemberAsync(member.ToRow(guild.ID));
        guild.Members[client.ID] = member;
        ByMember[client.ID] = new Membership(guild, member);
        await RefreshAsync(client);
        await client.SendAsync(new MsgUserAttrib(client.ID, MsgUserAttrib.AttributeType.GuildBattlePower,
            ArsenalConfig.SharedBattlePower(guild.Arsenal.TotalBattlePower, member.Rank)));
        await NotifyAsync(guild, $"{character.Name} has joined the guild.");
        LogEvents.For(typeof(Guilds), LogEvents.GuildJoined).Information(
            "{Name} joined guild {Guild} (guild {GuildId}, recruited by {Recruiter})",
            character.Name, guild.Name, guild.ID, recruiter.Character.Name);
    }

    private static async Task LeaveAsync(Client client)
    {
        var membership = Of(client.ID);
        if (membership == null || membership.Member.Rank == GuildRank.Leader)
        {
            Reject(client, "leave", membership?.Guild.Name, membership == null ? "no_guild" : "leader");
            if (membership != null)
                await Talk.NoticeAsync(client, "The guild leader can't leave the guild. Pass on the leadership first.");
            return;
        }
        await RemoveAsync(membership.Guild, membership.Member, "left", null);
    }

    private static async Task RemoveAsync(Guild guild, GuildMember member, string reason, string by)
    {
        var removedItems = new List<(TotemPoleType Pole, uint ItemID)>();
        foreach (var pole in guild.Arsenal.Poles.Values)
        {
            foreach (var entry in pole.Items.Values.Where(e => e.CharacterID == member.CharacterID).ToList())
            {
                pole.Items.Remove(entry.ItemID);
                ByInscribedItem.TryRemove(entry.ItemID, out _);
                removedItems.Add((pole.Type, entry.ItemID));
            }
        }
        if (removedItems.Count > 0)
            await GuildsRepository.RemoveMemberTotemsAsync(member.CharacterID);

        await GuildsRepository.RemoveMemberAsync(member.CharacterID);
        guild.Members.Remove(member.CharacterID);
        ByMember.TryRemove(member.CharacterID, out _);

        if (removedItems.Count > 0)
            await RecalculateArsenalAsync(guild);

        if (Online(member.CharacterID) is Client player)
        {
            foreach (var (poleType, itemID) in removedItems)
                await player.SendAsync(new MsgTotemPole
                {
                    Action = MsgTotemPole.TotemPoleAction.Remove,
                    TotemType = (uint)poleType,
                    ItemID = itemID,
                });
            await player.SendAsync(new MsgUserAttrib(player.ID, MsgUserAttrib.AttributeType.GuildBattlePower, 0));
            await RefreshAsync(player);
            if (reason == "kicked")
                await Talk.NoticeAsync(player, $"You have been expelled from the guild {guild.Name}.");
        }
        await NotifyAsync(guild, reason == "kicked"
            ? $"{member.Name} has been expelled from the guild by {by}."
            : $"{member.Name} has left the guild.");
        LogEvents.For(typeof(Guilds), LogEvents.GuildLeft).Information(
            "{Name} left guild {Guild} (guild {GuildId}, {Reason}, by {By})",
            member.Name, guild.Name, guild.ID, reason, by);
    }

    private static Task SendNameAsync(Client client, uint guildID)
    {
        if (!ById.TryGetValue(guildID, out var guild))
            return Task.CompletedTask;
        return client.SendAsync(new MsgName
        {
            Action = MsgName.NameAction.Guild,
            Data = guild.ID,
            Strings = new List<string> { guild.Summary },
        });
    }

}
