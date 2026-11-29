namespace Fetih.Game.Social;

using System.Globalization;
using static Fetih.Game.Packets.MsgSyndicate;

public static partial class Guilds
{
    // Asking a guild whose leader asked first makes the alliance
    private static async Task AllyAsync(Client client, Guild target)
    {
        var guild = LedBy(client);
        Client targetLeader = target == null ? null : Online(target.LeaderID);
        string reason =
            guild == null ? "not_leader" :
            target == null || target == guild ? "no_guild" :
            guild.Allies.Contains(target.ID) ? "already_allied" :
            guild.Enemies.Contains(target.ID) ? "enemy" :
            guild.Allies.Count >= Guild.MaxAllies ? "allies_full" :
            target.Allies.Count >= Guild.MaxAllies ? "their_allies_full" :
            targetLeader == null ? "leader_offline" :
            null;
        if (reason != null)
        {
            Reject(client, "ally", target?.Name, reason);
            string notice = reason switch
            {
                "enemy" => $"You must remove the guild {target.Name} from your enemies first.",
                "allies_full" => "Your guild has too many allies.",
                "their_allies_full" => $"The guild {target.Name} has too many allies.",
                "leader_offline" => $"The leader of the guild {target.Name} is not online.",
                _ => null,
            };
            if (notice != null)
                await Talk.NoticeAsync(client, notice);
            return;
        }

        if (AllyRequests.TryGetValue(target.ID, out var asked) && asked == guild.ID)
        {
            AllyRequests.Remove(target.ID);
            guild.Allies.Add(target.ID);
            target.Allies.Add(guild.ID);
            await GuildsRepository.SetRelationAsync(guild.ID, target.ID, Guild.RelationAlly);
            await GuildsRepository.SetRelationAsync(target.ID, guild.ID, Guild.RelationAlly);
            await BroadcastAsync(guild, RelationEntry(MsgName.NameAction.SetAlly, target));
            await BroadcastAsync(target, RelationEntry(MsgName.NameAction.SetAlly, guild));
            await NotifyAsync(guild, $"The guild {target.Name} is now our ally.");
            await NotifyAsync(target, $"The guild {guild.Name} is now our ally.");
            LogRelation(client, guild, target, "ally");
            return;
        }
        AllyRequests[guild.ID] = target.ID;
        await targetLeader.SendAsync(new MsgSyndicate(SyndicateAction.AllyRequest, guild.ID, guild.Name));
        await Talk.NoticeAsync(client, $"You asked the guild {target.Name} for an alliance.");
    }

    private static async Task UnallyAsync(Client client, string name)
    {
        var guild = LedBy(client);
        var target = ById.Values.FirstOrDefault(g => Named(g, name));
        if (guild == null || target == null || !guild.Allies.Contains(target.ID))
        {
            Reject(client, "unally", name, guild == null ? "not_leader" : "not_allied");
            return;
        }
        guild.Allies.Remove(target.ID);
        target.Allies.Remove(guild.ID);
        await GuildsRepository.RemoveRelationAsync(guild.ID, target.ID);
        await GuildsRepository.RemoveRelationAsync(target.ID, guild.ID);
        await BroadcastAsync(guild, new MsgSyndicate(SyndicateAction.Unally, target.ID));
        await BroadcastAsync(target, new MsgSyndicate(SyndicateAction.Unally, guild.ID));
        await NotifyAsync(guild, $"The guild {target.Name} is no longer our ally.");
        await NotifyAsync(target, $"The guild {guild.Name} has ended our alliance.");
        LogRelation(client, guild, target, "unally");
    }

    private static async Task EnemyAsync(Client client, string name)
    {
        var guild = LedBy(client);
        var target = ById.Values.FirstOrDefault(g => Named(g, name));
        string reason =
            guild == null ? "not_leader" :
            target == null || target == guild ? "no_guild" :
            guild.Enemies.Contains(target.ID) ? "already_enemy" :
            guild.Allies.Contains(target.ID) ? "ally" :
            guild.Enemies.Count >= Guild.MaxEnemies ? "enemies_full" :
            null;
        if (reason != null)
        {
            Reject(client, "enemy", name, reason);
            if (reason == "ally")
                await Talk.NoticeAsync(client, $"You must end the alliance with the guild {target.Name} first.");
            else if (reason == "no_guild")
                await Talk.NoticeAsync(client, $"There is no guild named {name}.");
            return;
        }
        guild.Enemies.Add(target.ID);
        await GuildsRepository.SetRelationAsync(guild.ID, target.ID, Guild.RelationEnemy);
        await BroadcastAsync(guild, RelationEntry(MsgName.NameAction.SetEnemy, target));
        await NotifyAsync(guild, $"The guild {target.Name} is now our enemy.");
        await NotifyAsync(target, $"The guild {guild.Name} has made us their enemy.");
        LogRelation(client, guild, target, "enemy");
    }

    private static async Task UnenemyAsync(Client client, string name)
    {
        var guild = LedBy(client);
        var target = ById.Values.FirstOrDefault(g => Named(g, name));
        if (guild == null || target == null || !guild.Enemies.Remove(target.ID))
        {
            Reject(client, "unenemy", name, guild == null ? "not_leader" : "not_enemy");
            return;
        }
        await GuildsRepository.RemoveRelationAsync(guild.ID, target.ID);
        await BroadcastAsync(guild, new MsgSyndicate(SyndicateAction.Unenemy, target.ID));
        await NotifyAsync(guild, $"The guild {target.Name} is no longer our enemy.");
        await NotifyAsync(target, $"The guild {guild.Name} has removed us from their enemies.");
        LogRelation(client, guild, target, "unenemy");
    }

    private static async Task DonateAsync(Client client, uint amount, bool conquerPoints)
    {
        var membership = Of(client.ID);
        string kind = conquerPoints ? "donate_cps" : "donate_silver";
        if (membership == null || amount == 0)
        {
            Reject(client, kind, membership?.Guild.Name, membership == null ? "no_guild" : "amount");
            return;
        }
        bool paid = conquerPoints
            ? await Progress.ChangeConquerPointsAsync(client, -amount, "guild_donation")
            : await Progress.ChangeSilverAsync(client, -amount, "guild_donation");
        if (!paid)
        {
            Reject(client, kind, membership.Guild.Name, conquerPoints ? "cps" : "silver");
            await Talk.NoticeAsync(client, conquerPoints ? "You don't have enough CPs." : "You don't have enough silver.");
            return;
        }

        var guild = membership.Guild;
        var member = membership.Member;
        if (conquerPoints)
        {
            guild.ConquerPointsFund = Add(guild.ConquerPointsFund, amount);
            member.ConquerPointsDonation = Add(member.ConquerPointsDonation, amount);
        }
        else
        {
            guild.Fund += amount;
            member.SilverDonation = Add(member.SilverDonation, amount);
        }
        await GuildsRepository.SaveAsync(guild.ToRow());
        await GuildsRepository.SaveMemberAsync(member.ToRow(guild.ID));
        await client.SendAsync(new MsgSyndicateAttributeInfo(guild, member));
        await client.SendAsync(new MsgSynpOffer(member));
        LogEvents.For(typeof(Guilds), LogEvents.GuildDonated).Information(
            "{Name} donated {Amount} {Currency} to guild {Guild} (guild {GuildId}, fund {Fund}, CP fund {ConquerPointsFund})",
            client.Character.Name, amount, conquerPoints ? "cps" : "silver", guild.Name, guild.ID,
            guild.Fund, guild.ConquerPointsFund);
    }

    private static async Task SetRequirementsAsync(Client client, MsgSyndicate msg)
    {
        var guild = LedBy(client);
        if (guild == null)
        {
            Reject(client, "requirements", null, "not_leader");
            return;
        }
        guild.RequiredLevel = Math.Clamp(msg.RequiredLevel, 1, 140);
        guild.RequiredRebirths = Math.Min(msg.RequiredRebirths, 2);
        guild.RequiredProfessions = msg.RequiredProfessions & 0x7F;
        await GuildsRepository.SaveAsync(guild.ToRow());
        await client.SendAsync(new MsgSyndicateAttributeInfo(guild, Of(client.ID)?.Member));
    }

    private static async Task AnnounceAsync(Client client, string text)
    {
        var guild = LedBy(client);
        if (guild == null)
        {
            Reject(client, "announce", null, "not_leader");
            await Talk.NoticeAsync(client, "Only the guild leader can change the announcement.");
            return;
        }
        guild.Announcement = text.Length > MaxAnnouncement ? text[..MaxAnnouncement] : text;
        guild.AnnouncementDate = Guild.Today;
        await GuildsRepository.SaveAsync(guild.ToRow());
        await BroadcastAsync(guild, new MsgSyndicate(SyndicateAction.Announce, guild.AnnouncementDate, guild.Announcement));
        LogEvents.For(typeof(Guilds), LogEvents.GuildAnnounced).Information(
            "{Name} set the announcement of guild {Guild} (guild {GuildId}): {Text}",
            client.Character.Name, guild.Name, guild.ID, guild.Announcement);
    }

    private static async Task SetRankAsync(Client client, string name, GuildRank rank)
    {
        var guild = LedBy(client);
        var target = guild?.Find(name);
        string reason =
            guild == null ? "not_leader" :
            target == null ? "not_member" :
            target.CharacterID == client.ID ? "self" :
            target.Rank == rank ? "same_rank" :
            rank == GuildRank.DeputyLeader && guild.Deputies >= Guild.MaxDeputies ? "deputies_full" :
            null;
        if (reason != null)
        {
            Reject(client, rank == GuildRank.Member ? "discharge" : "promote", name, reason);
            if (reason == "deputies_full")
                await Talk.NoticeAsync(client, "All the deputy leader posts are taken.");
            return;
        }
        target.Rank = rank;
        await GuildsRepository.SaveMemberAsync(target.ToRow(guild.ID));
        if (Online(target.CharacterID) is Client player)
        {
            await RefreshAsync(player);
            await player.SendAsync(new MsgUserAttrib(player.ID, MsgUserAttrib.AttributeType.GuildBattlePower,
                ArsenalConfig.SharedBattlePower(guild.Arsenal.TotalBattlePower, target.Rank)));
        }
        await NotifyAsync(guild, rank == GuildRank.DeputyLeader
            ? $"{client.Character.Name} has appointed {target.Name} as deputy leader."
            : $"{target.Name} is no longer a deputy leader.");
        LogRank(client, guild, target, rank == GuildRank.Member ? "discharge" : "promote");
    }

    // Each position: rank, taken, posts, then two zeros
    private static Task SendPromotionListAsync(Client client)
    {
        var guild = Of(client.ID)?.Guild;
        if (guild == null)
            return Task.CompletedTask;
        return client.SendAsync(new MsgSyndicate(SyndicateAction.PromotionList, 0,
            $"{(int)GuildRank.Leader} 1 1 0 0",
            $"{(int)GuildRank.DeputyLeader} {guild.Deputies} {Guild.MaxDeputies} 0 0"));
    }

}
