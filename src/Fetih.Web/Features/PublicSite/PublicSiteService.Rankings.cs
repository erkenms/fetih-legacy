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

public sealed partial class PublicSiteService
{
    public async Task<RankingPage<LevelRankEntry>> GetLevelRankingAsync(
        int? baseClass = null, int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string key = $"public:rank:level:{baseClass?.ToString() ?? "all"}:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            return await QueryLevelRankingAsync(db, baseClass, page, pageSize);
        });
        return result!;
    }

    public async Task<RankingPage<NobilityRankEntry>> GetNobilityRankingAsync(
        int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        var board = await GetCachedNobilityBoardAsync(cache);
        var items = board.Entries.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
        return new RankingPage<NobilityRankEntry>(items, board.Entries.Length, page, pageSize, board.CachedAt);
    }

    public async Task<RankingPage<GuildRankEntry>> GetGuildRankingAsync(
        string sort = "fund", int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string sortKey = sort == "members" ? "members" : "fund";
        string key = $"public:rank:guilds:{sortKey}:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            return await QueryGuildRankingAsync(db, sortKey, page, pageSize);
        });
        return result!;
    }

    public async Task<RankingPage<ArenaRankEntry>> GetArenaRankingAsync(
        string kind = "points", int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string kindKey = kind == "honor" ? "honor" : "points";
        string key = $"public:rank:arena:{kindKey}:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            return await QueryArenaRankingAsync(db, kindKey, page, pageSize);
        });
        return result!;
    }

    public async Task<ArenaSeasonInfo[]> GetArenaSeasonsAsync()
    {
        var seasons = await cache.GetOrCreateAsync("public:rank:arena:seasons", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            return await db.ArenaSeasons.AsNoTracking()
                .GroupBy(s => s.Season)
                .OrderByDescending(g => g.Key)
                .Select(g => new ArenaSeasonInfo(g.Key, g.Count()))
                .ToArrayAsync();
        });
        return seasons!;
    }

    public async Task<RankingPage<ArenaSeasonRankEntry>> GetArenaSeasonRankingAsync(
        uint season, int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string key = $"public:rank:arena:season:{season}:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            var query = db.ArenaSeasons.AsNoTracking().Where(s => s.Season == season);
            int total = await query.CountAsync();
            var items = await query
                .OrderBy(s => s.Rank)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(s => new ArenaSeasonRankEntry(s.Rank, s.CharacterID, s.Name, s.Level, s.Class, s.Points, s.Wins, s.Losses))
                .ToArrayAsync();
            return new RankingPage<ArenaSeasonRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
        });
        return result!;
    }

    public async Task<RankingPage<FlowerRankEntry>> GetFlowerRankingAsync(
        string kind = "redRose", int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string kindKey = kind switch
        {
            "lily" or "orchid" or "tulip" or "total" => kind,
            _ => "redRose"
        };
        string key = $"public:rank:flowers:{kindKey}:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            var joined = from f in db.Flowers.AsNoTracking()
                         join c in db.Characters.AsNoTracking() on f.CharacterID equals c.CharacterID
                         select new { f, c.Name, c.Avatar, c.Level, c.CurrentClass };

            var filtered = kindKey switch
            {
                "lily" => joined.Where(x => x.f.Lilies > 0).OrderByDescending(x => x.f.Lilies).ThenBy(x => x.f.CharacterID),
                "orchid" => joined.Where(x => x.f.Orchids > 0).OrderByDescending(x => x.f.Orchids).ThenBy(x => x.f.CharacterID),
                "tulip" => joined.Where(x => x.f.Tulips > 0).OrderByDescending(x => x.f.Tulips).ThenBy(x => x.f.CharacterID),
                "total" => joined.Where(x => x.f.RedRoses + x.f.Lilies + x.f.Orchids + x.f.Tulips > 0)
                    .OrderByDescending(x => (ulong)x.f.RedRoses + x.f.Lilies + x.f.Orchids + x.f.Tulips)
                    .ThenBy(x => x.f.CharacterID),
                _ => joined.Where(x => x.f.RedRoses > 0).OrderByDescending(x => x.f.RedRoses).ThenBy(x => x.f.CharacterID),
            };

            int total = await filtered.CountAsync();
            var rows = await filtered.Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync();
            int offset = (page - 1) * pageSize;
            var items = rows.Select((x, idx) =>
            {
                uint amount = kindKey switch
                {
                    "lily" => x.f.Lilies,
                    "orchid" => x.f.Orchids,
                    "tulip" => x.f.Tulips,
                    "total" => (uint)Math.Min((ulong)x.f.RedRoses + x.f.Lilies + x.f.Orchids + x.f.Tulips, uint.MaxValue),
                    _ => x.f.RedRoses,
                };
                return new FlowerRankEntry(offset + idx + 1, x.f.CharacterID, x.Name, x.Avatar, x.Level, x.CurrentClass,
                    amount, x.f.RedRoses, x.f.Lilies, x.f.Orchids, x.f.Tulips);
            }).ToArray();
            return new RankingPage<FlowerRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
        });
        return result!;
    }

    public async Task<RankingPage<PkRankEntry>> GetPkRankingAsync(
        int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string key = $"public:rank:pk:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            var query = db.Characters.AsNoTracking().Where(c => c.KillPoints > 0);
            int total = await query.CountAsync();
            var rows = await (
                from c in query
                join sm in db.SyndicateMembers.AsNoTracking() on c.CharacterID equals sm.CharacterID into smg
                from sm in smg.DefaultIfEmpty()
                join s in db.Syndicates.AsNoTracking() on sm.SyndicateID equals s.SyndicateID into sg
                from s in sg.DefaultIfEmpty()
                orderby c.KillPoints descending, c.Level descending, c.CharacterID ascending
                select new
                {
                    c.CharacterID,
                    c.Name,
                    c.Avatar,
                    c.Level,
                    c.Rebirths,
                    c.CurrentClass,
                    c.KillPoints,
                    GuildId = (uint?)s.SyndicateID,
                    GuildName = s != null ? s.Name : null,
                })
                .Skip((page - 1) * pageSize).Take(pageSize)
                .ToArrayAsync();

            int offset = (page - 1) * pageSize;
            var items = rows.Select((x, idx) => new PkRankEntry(
                offset + idx + 1, x.CharacterID, x.Name, x.Avatar, x.Level, x.Rebirths, x.CurrentClass,
                x.KillPoints, x.GuildId, x.GuildName)).ToArray();
            return new RankingPage<PkRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
        });
        return result!;
    }

    public async Task<RankingPage<FamilyRankEntry>> GetFamilyRankingAsync(
        int page = 1, int pageSize = DefaultPageSize)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        string key = $"public:rank:families:{page}:{pageSize}";
        var result = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = RankingCacheDuration;
            await using var db = new ServerDbContext();
            int total = await db.Families.AsNoTracking().CountAsync();
            var rows = await (
                from f in db.Families.AsNoTracking()
                join leader in db.Characters.AsNoTracking() on f.LeaderID equals leader.CharacterID into lg
                from leader in lg.DefaultIfEmpty()
                orderby f.Fund descending, f.Level descending, f.FamilyID ascending
                select new
                {
                    f.FamilyID,
                    f.Name,
                    f.Level,
                    f.LeaderID,
                    LeaderName = leader != null ? leader.Name : null,
                    f.Fund,
                    MemberCount = db.FamilyMembers.Count(m => m.FamilyID == f.FamilyID),
                    OccupiedMaps = db.FamilyOccupations.Count(o => o.FamilyID == f.FamilyID),
                })
                .Skip((page - 1) * pageSize).Take(pageSize)
                .ToArrayAsync();

            int offset = (page - 1) * pageSize;
            var items = rows.Select((x, idx) => new FamilyRankEntry(
                offset + idx + 1, x.FamilyID, x.Name, x.Level, x.LeaderID, x.LeaderName,
                x.MemberCount, x.Fund, x.OccupiedMaps)).ToArray();
            return new RankingPage<FamilyRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
        });
        return result!;
    }


    private static async Task<RankingPage<LevelRankEntry>> QueryLevelRankingAsync(
        ServerDbContext db, int? baseClass, int page, int pageSize)
    {
        var query = db.Characters.AsNoTracking().AsQueryable();
        if (baseClass.HasValue)
        {
            int min = baseClass.Value;
            int max = min == 100 ? 149 : min + 9;
            query = query.Where(c => c.CurrentClass >= min && c.CurrentClass <= max);
        }

        int total = await query.CountAsync();
        var rows = await (
            from c in query
            join sm in db.SyndicateMembers.AsNoTracking() on c.CharacterID equals sm.CharacterID into smg
            from sm in smg.DefaultIfEmpty()
            join s in db.Syndicates.AsNoTracking() on sm.SyndicateID equals s.SyndicateID into sg
            from s in sg.DefaultIfEmpty()
            orderby c.Rebirths descending, c.Level descending, c.Experience descending, c.CharacterID ascending
            select new
            {
                c.CharacterID,
                c.Name,
                c.Avatar,
                c.Level,
                c.Rebirths,
                c.CurrentClass,
                GuildId = (uint?)s.SyndicateID,
                GuildName = s != null ? s.Name : null,
            })
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToArrayAsync();

        int offset = (page - 1) * pageSize;
        var items = rows.Select((x, idx) => new LevelRankEntry(
            offset + idx + 1, x.CharacterID, x.Name, x.Avatar, x.Level, x.Rebirths, x.CurrentClass,
            x.GuildId, x.GuildName)).ToArray();
        return new RankingPage<LevelRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
    }

    private static async Task<RankingPage<GuildRankEntry>> QueryGuildRankingAsync(
        ServerDbContext db, string sort, int page, int pageSize)
    {
        var gw = await db.GuildWar.AsNoTracking().FirstOrDefaultAsync();
        uint holderId = gw?.HolderGuildID ?? 0;
        uint winnerId = gw?.WinnerGuildID ?? 0;

        int total = await db.Syndicates.AsNoTracking().CountAsync();
        var baseQuery =
            from s in db.Syndicates.AsNoTracking()
            join leader in db.Characters.AsNoTracking() on s.LeaderID equals leader.CharacterID into lg
            from leader in lg.DefaultIfEmpty()
            select new
            {
                s.SyndicateID,
                s.Name,
                s.Level,
                s.LeaderID,
                LeaderName = leader != null ? leader.Name : null,
                MemberCount = db.SyndicateMembers.Count(m => m.SyndicateID == s.SyndicateID),
                s.Fund,
                s.ConquerPointsFund,
            };

        var ordered = sort == "members"
            ? baseQuery.OrderByDescending(x => x.MemberCount).ThenByDescending(x => x.Fund).ThenBy(x => x.SyndicateID)
            : baseQuery.OrderByDescending(x => x.Fund).ThenByDescending(x => x.MemberCount).ThenBy(x => x.SyndicateID);

        var rows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync();
        int offset = (page - 1) * pageSize;
        var items = rows.Select((x, idx) => new GuildRankEntry(
            offset + idx + 1,
            x.SyndicateID,
            x.Name,
            x.Level,
            x.LeaderID,
            x.LeaderName,
            x.MemberCount,
            x.Fund,
            x.ConquerPointsFund,
            x.SyndicateID == holderId,
            x.SyndicateID == winnerId)).ToArray();
        return new RankingPage<GuildRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
    }

    private static async Task<RankingPage<ArenaRankEntry>> QueryArenaRankingAsync(
        ServerDbContext db, string kind, int page, int pageSize)
    {
        var joined =
            from a in db.Arena.AsNoTracking()
            join c in db.Characters.AsNoTracking() on a.CharacterID equals c.CharacterID
            select new
            {
                a.CharacterID,
                c.Name,
                c.Avatar,
                c.Level,
                c.CurrentClass,
                a.Points,
                a.HonorTotal,
                a.WinsToday,
                a.LossesToday,
                a.WinsTotal,
                a.LossesTotal,
            };

        var ordered = kind == "honor"
            ? joined.Where(x => x.HonorTotal > 0).OrderByDescending(x => x.HonorTotal).ThenByDescending(x => x.Points).ThenBy(x => x.CharacterID)
            : joined.OrderByDescending(x => x.Points).ThenByDescending(x => x.WinsTotal).ThenBy(x => x.CharacterID);

        int total = await ordered.CountAsync();
        var rows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync();
        int offset = (page - 1) * pageSize;
        var items = rows.Select((x, idx) => new ArenaRankEntry(
            offset + idx + 1, x.CharacterID, x.Name, x.Avatar, x.Level, x.CurrentClass,
            x.Points, x.HonorTotal, x.WinsToday, x.LossesToday, x.WinsTotal, x.LossesTotal)).ToArray();
        return new RankingPage<ArenaRankEntry>(items, total, page, pageSize, DateTime.UtcNow);
    }

    private static async Task<NobilityBoardCache> BuildNobilityBoardAsync(ServerDbContext db)
    {
        var rows = await (
            from n in db.Nobility.AsNoTracking()
            join c in db.Characters.AsNoTracking() on n.CharacterID equals c.CharacterID
            where n.Donation > 0
            select new { n.CharacterID, n.Donation, c.Name, c.Avatar, c.Level, c.CurrentClass, c.Mesh })
            .ToArrayAsync();

        var ordered = NobilityBoard.Order(rows.Select(r => new Donor(r.CharacterID, r.Name, r.Mesh, r.Donation)));
        var standings = NobilityBoard.Rank(ordered);
        var byId = rows.ToDictionary(r => r.CharacterID);
        var donations = rows.ToDictionary(r => r.CharacterID, r => r.Donation);

        var entries = ordered.Select((donor, idx) =>
        {
            var row = byId[donor.ID];
            var standing = standings[donor.ID];
            return new NobilityRankEntry(
                idx + 1,
                donor.ID,
                donor.Name,
                row.Avatar,
                row.Level,
                row.CurrentClass,
                standing.Rank.ToString(),
                donor.Donation);
        }).ToArray();

        return new NobilityBoardCache(entries, standings, donations, DateTime.UtcNow);
    }

    private sealed record HomeSnapshot(
        GuildWarSummary? GuildWar,
        LevelRankEntry[] TopPlayers,
        NobilityRankEntry[] TopNobility,
        GuildRankEntry[] TopGuilds,
        ArenaRankEntry[] TopArena,
        NewCharacterEntry[] NewCharacters,
        HomeCounts Counts);

    internal sealed record NobilityBoardCache(
        NobilityRankEntry[] Entries,
        Dictionary<uint, Standing> Standings,
        Dictionary<uint, ulong> Donations,
        DateTime CachedAt);
}
