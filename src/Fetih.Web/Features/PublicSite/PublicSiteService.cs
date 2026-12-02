namespace Fetih.Web.Features.PublicSite;

using System.Globalization;
using System.Security.Claims;
using Fetih.Game.Database;
using Fetih.Game.Nobility;
using Fetih.Shared.Models.Admin;
using Fetih.Web.Audit;
using Fetih.Web.Auth;
using Fetih.Web.Game;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

public sealed partial class PublicSiteService(
    IMemoryCache cache,
    GameRpc rpc,
    AuditLog audit)
{
    public const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;
    private static readonly TimeSpan RankingCacheDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan StatusCacheDuration = TimeSpan.FromSeconds(15);

    public bool GameConnected => rpc.Connected;

    public async Task<PublicHomeResponse> GetHomeAsync(CancellationToken ct = default)
    {
        var (online, onlineCount) = await this.GetOnlineStatusAsync();
        var homeData = await cache.GetOrCreateAsync("public:home", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();

            var gw = await GetGuildWarSummaryAsync(db);
            var topPlayers = (await QueryLevelRankingAsync(db, null, 1, 10)).Items;
            var topNobility = (await BuildNobilityBoardAsync(db)).Entries.Take(10).ToArray();
            var topGuilds = (await QueryGuildRankingAsync(db, "fund", 1, 10)).Items;
            var topArena = (await QueryArenaRankingAsync(db, "points", 1, 10)).Items;
            // No creation date is stored; IDs are handed out in order
            var newCharacters = await db.Characters.AsNoTracking()
                .OrderByDescending(c => c.CharacterID)
                .Take(10)
                .Select(c => new NewCharacterEntry(c.CharacterID, c.Name, c.Avatar, c.Level, c.CurrentClass))
                .ToArrayAsync(ct);

            var lines = await db.Characters.AsNoTracking()
                .GroupBy(c => c.CurrentClass >= 100 ? 100 : c.CurrentClass / 10 * 10)
                .Select(g => new { Line = g.Key, Count = g.Count() })
                .ToArrayAsync(ct);
            var counts = new HomeCounts(
                lines.Sum(l => l.Count),
                await db.Syndicates.AsNoTracking().CountAsync(ct),
                await db.Characters.AsNoTracking().Select(c => (int?)c.Level).MaxAsync(ct) ?? 0,
                [.. lines.OrderByDescending(l => l.Count).Select(l => (l.Line, l.Count))]);

            return new HomeSnapshot(gw, topPlayers, topNobility, topGuilds, topArena, newCharacters, counts);
        });

        return new PublicHomeResponse(
            online,
            onlineCount,
            homeData!.GuildWar,
            homeData.TopPlayers,
            homeData.TopNobility,
            homeData.TopGuilds,
            homeData.TopArena,
            homeData.NewCharacters,
            homeData.Counts);
    }

    public async Task<(bool Online, int? Players)> GetOnlineStatusAsync() =>
        await cache.GetOrCreateAsync("public:status", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = StatusCacheDuration;
            if (!rpc.Connected)
                return (false, (int?)null);
            try
            {
                var status = await rpc.CallAsync<ServerState>("ServerStatus");
                return (true, (int?)status.Players);
            }
            catch
            {
                return (false, (int?)null);
            }
        });


    public async Task<PublicCharacterResponse?> GetCharacterAsync(uint id)
    {
        await using var db = new ServerDbContext();
        var ch = await db.Characters.AsNoTracking().FirstOrDefaultAsync(c => c.CharacterID == id);
        if (ch == null)
            return null;

        var guild = await (
            from sm in db.SyndicateMembers.AsNoTracking()
            join s in db.Syndicates.AsNoTracking() on sm.SyndicateID equals s.SyndicateID
            where sm.CharacterID == id
            select new PublicCharacterGuild(s.SyndicateID, s.Name, sm.Rank))
            .FirstOrDefaultAsync();

        var family = await (
            from fm in db.FamilyMembers.AsNoTracking()
            join f in db.Families.AsNoTracking() on fm.FamilyID equals f.FamilyID
            where fm.CharacterID == id
            select new PublicCharacterFamily(f.FamilyID, f.Name, fm.Rank))
            .FirstOrDefaultAsync();

        var board = await GetCachedNobilityBoardAsync(cache);
        PublicCharacterNobility? nobility = null;
        if (board.Standings.TryGetValue(id, out var standing))
        {
            ulong donation = board.Donations.TryGetValue(id, out var d) ? d : 0;
            nobility = new PublicCharacterNobility(
                standing.Rank.ToString(),
                standing.Position >= 0 ? standing.Position + 1 : null,
                donation);
        }

        var fl = await db.Flowers.AsNoTracking().FirstOrDefaultAsync(f => f.CharacterID == id);
        var flowers = fl == null ? null : new PublicCharacterFlowers(fl.RedRoses, fl.Lilies, fl.Orchids, fl.Tulips);

        var ar = await db.Arena.AsNoTracking().FirstOrDefaultAsync(a => a.CharacterID == id);
        var arena = ar == null ? null : new PublicCharacterArena(ar.Points, ar.HonorTotal, ar.WinsTotal, ar.LossesTotal);

        var subs = await db.SubClasses.AsNoTracking()
            .Where(s => s.CharacterID == id)
            .OrderBy(s => s.SubClassID)
            .Select(s => new PublicCharacterSubClass(s.SubClassID, s.Level, s.Phase, s.SubClassID == ch.ActiveSubClass))
            .ToArrayAsync();

        string? spouse = string.IsNullOrWhiteSpace(ch.Spouse) || ch.Spouse == "None" ? null : ch.Spouse;

        return new PublicCharacterResponse(
            ch.CharacterID,
            ch.Name,
            ch.Avatar,
            ch.Mesh,
            ch.Level,
            ch.Rebirths,
            ch.CurrentClass,
            ch.PreviousClass,
            ch.AncestorClass,
            spouse,
            ch.KillPoints,
            ch.Virtue,
            ch.QuizPoints,
            DateTime.SpecifyKind(ch.Registered, DateTimeKind.Utc),
            guild,
            family,
            nobility,
            flowers,
            arena,
            subs);
    }

    public async Task<PublicGuildResponse?> GetGuildAsync(uint id)
    {
        await using var db = new ServerDbContext();
        var g = await db.Syndicates.AsNoTracking().FirstOrDefaultAsync(s => s.SyndicateID == id);
        if (g == null)
            return null;

        var leaderName = await db.Characters.AsNoTracking()
            .Where(c => c.CharacterID == g.LeaderID)
            .Select(c => c.Name)
            .FirstOrDefaultAsync();

        var gw = await db.GuildWar.AsNoTracking().FirstOrDefaultAsync();
        bool isHolder = gw != null && gw.HolderGuildID == id;
        bool isWinner = gw != null && gw.WinnerGuildID == id;

        var relations = await (
            from r in db.SyndicateRelations.AsNoTracking()
            join t in db.Syndicates.AsNoTracking() on r.TargetID equals t.SyndicateID
            where r.SyndicateID == id
            orderby t.Name
            select new { r.Kind, t.SyndicateID, t.Name })
            .ToArrayAsync();

        var allies = relations.Where(r => r.Kind == 1).Select(r => new PublicGuildRelation(r.SyndicateID, r.Name)).ToArray();
        var enemies = relations.Where(r => r.Kind == 2).Select(r => new PublicGuildRelation(r.SyndicateID, r.Name)).ToArray();

        var members = await (
            from m in db.SyndicateMembers.AsNoTracking()
            join c in db.Characters.AsNoTracking() on m.CharacterID equals c.CharacterID
            where m.SyndicateID == id
            orderby m.Rank descending, c.Level descending, c.Name ascending
            select new PublicGuildMember(c.CharacterID, c.Name, c.Avatar, c.Level, c.CurrentClass, m.Rank, m.Joined))
            .ToArrayAsync();

        return new PublicGuildResponse(
            g.SyndicateID,
            g.Name,
            g.Level,
            g.LeaderID,
            leaderName,
            string.IsNullOrWhiteSpace(g.Announcement) ? null : g.Announcement,
            g.Fund,
            g.ConquerPointsFund,
            g.Created,
            isHolder,
            isWinner,
            allies,
            enemies,
            members);
    }

    public async Task<string?> DisbandGuildAsync(uint id, ClaimsPrincipal user, CancellationToken ct = default)
    {
        object? before;
        string name;
        await using (var db = new ServerDbContext())
        {
            var guild = await db.Syndicates.AsNoTracking().SingleOrDefaultAsync(g => g.SyndicateID == id, ct);
            if (guild == null)
                return "not_found";
            int memberCount = await db.SyndicateMembers.CountAsync(m => m.SyndicateID == id, ct);
            name = guild.Name;
            before = new { guild.SyndicateID, guild.Name, guild.Level, guild.Fund, guild.ConquerPointsFund, memberCount };
        }

        var result = await rpc.CallAsync<AdminResult>("DisbandGuild",
            new GuildArgs { ActorAccountID = user.AccountId(), GuildID = id });
        if (!result.Ok)
            return "not_found";

        await audit.WriteAsync("guild.disband", "guild", id.ToString(CultureInfo.InvariantCulture),
            before: before, summary: $"Disbanded {name}");
        cache.Remove("public:home");
        return null;
    }

    internal static async Task<NobilityBoardCache> GetCachedNobilityBoardAsync(IMemoryCache cache)
    {
        var board = await cache.GetOrCreateAsync("public:rank:nobility:board", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            return await BuildNobilityBoardAsync(db);
        });
        return board!;
    }

    private static (int Page, int PageSize) NormalizePage(int page, int pageSize) =>
        (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));

    private static async Task<GuildWarSummary?> GetGuildWarSummaryAsync(ServerDbContext db)
    {
        var gw = await db.GuildWar.AsNoTracking().FirstOrDefaultAsync();
        if (gw == null || (gw.HolderGuildID == 0 && gw.WinnerGuildID == 0))
            return null;

        uint? holderId = gw.HolderGuildID == 0 ? null : gw.HolderGuildID;
        uint? winnerId = gw.WinnerGuildID == 0 ? null : gw.WinnerGuildID;
        string? holderName = holderId == null
            ? null
            : await db.Syndicates.AsNoTracking().Where(s => s.SyndicateID == holderId).Select(s => s.Name).FirstOrDefaultAsync();
        string? winnerName = winnerId == null
            ? null
            : await db.Syndicates.AsNoTracking().Where(s => s.SyndicateID == winnerId).Select(s => s.Name).FirstOrDefaultAsync();

        DateTime? wonAt = gw.WonAt.HasValue ? DateTime.SpecifyKind(gw.WonAt.Value, DateTimeKind.Utc) : null;
        return new GuildWarSummary(holderId, holderName, winnerId, winnerName, wonAt);
    }

}
