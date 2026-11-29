namespace Fetih.Web.Features.Players;

using System.Security.Claims;
using Fetih.Shared.Models.Admin;
using Fetih.Web.Audit;
using Fetih.Web.Auth;
using Fetih.Web.Game;
using Microsoft.EntityFrameworkCore;
using AccountDbContext = Fetih.Account.Database.ServerDbContext;
using GameDbContext = Fetih.Game.Database.ServerDbContext;

public sealed class PlayerService(GameRpc rpc, AuditLog audit)
{
    public async Task<PlayerListResponse> ListAsync(string? q, bool onlineOnly, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        var onlineById = new Dictionary<uint, OnlinePlayer>();
        bool gameConnected = rpc.Connected;
        if (gameConnected)
        {
            try
            {
                foreach (var p in await rpc.CallAsync<List<OnlinePlayer>>("OnlinePlayers"))
                    onlineById[p.CharacterID] = p;
            }
            catch (GameOfflineException) { gameConnected = false; }
        }

        await using var gameDb = new GameDbContext();
        var chars = await gameDb.Characters.AsNoTracking()
            .Select(c => new { c.CharacterID, c.AccountID, c.Name, c.Level, c.MapID })
            .ToArrayAsync(ct);
        var charByAcc = chars.GroupBy(c => c.AccountID).ToDictionary(g => g.Key, g => g.First());

        await using var accDb = new AccountDbContext();
        var accounts = await accDb.Accounts.AsNoTracking()
            .Select(a => new { a.AccountID, a.Username, a.AuthorityID, a.StatusID, a.IPAddress })
            .ToArrayAsync(ct);

        string? term = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var rows = new List<PlayerListItem>();
        foreach (var a in accounts)
        {
            charByAcc.TryGetValue(a.AccountID, out var c);
            bool online = c != null && onlineById.TryGetValue(c.CharacterID, out var live);
            if (onlineOnly && !online) continue;
            if (term != null &&
                !a.Username.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                (c == null || !c.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
                a.AccountID.ToString() != term)
                continue;

            rows.Add(new PlayerListItem(a.AccountID, a.Username, a.AuthorityID, a.StatusID, a.IPAddress,
                c?.CharacterID, c?.Name, c?.Level ?? 0, c?.MapID ?? 0, online));
        }

        var ordered = rows.OrderByDescending(r => r.Online).ThenByDescending(r => r.Level).ThenBy(r => r.AccountId).ToArray();
        return new PlayerListResponse(ordered.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), ordered.Length, page, pageSize, gameConnected);
    }

    public async Task<string?> SetBanAsync(uint accountId, bool ban, ClaimsPrincipal user)
    {
        if (accountId == user.AccountId()) return "Kendi hesabını yasaklayamazsın.";
        await using var accDb = new AccountDbContext();
        var acc = await accDb.Accounts.FirstOrDefaultAsync(a => a.AccountID == accountId);
        if (acc == null) return "Hesap bulunamadı.";
        if (acc.AuthorityID >= (ushort)user.Authority()) return "Yetkin bu hesap için yeterli değil.";
        acc.StatusID = (ushort)(ban ? 3 : 1);
        await accDb.SaveChangesAsync();
        if (ban && rpc.Connected)
        {
            await using var gameDb = new GameDbContext();
            var charId = await gameDb.Characters.Where(c => c.AccountID == accountId).Select(c => (uint?)c.CharacterID).FirstOrDefaultAsync();
            if (charId is { } cid)
            {
                try { await rpc.CallAsync<AdminResult>("Kick", new KickArgs { ActorAccountID = user.AccountId(), CharacterID = cid, Reason = "Yasaklandı" }); }
                catch (GameOfflineException) { }
            }
        }
        await audit.WriteAsync(ban ? "player.ban" : "player.unban", "account", accountId.ToString());
        return null;
    }

    public async Task<string?> KickAsync(uint characterId, ClaimsPrincipal user)
    {
        var res = await rpc.CallAsync<AdminResult>("Kick", new KickArgs { ActorAccountID = user.AccountId(), CharacterID = characterId, Reason = "Yönetici tarafından çıkarıldı" });
        if (!res.Ok) return res.Error ?? "İşlem başarısız.";
        await audit.WriteAsync("player.kick", "character", characterId.ToString());
        return null;
    }
}
