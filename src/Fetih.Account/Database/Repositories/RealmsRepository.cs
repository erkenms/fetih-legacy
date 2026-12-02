namespace Fetih.Account.Database.Repositories;

using Fetih.Account.Database;
using Fetih.Account.Database.Models;
using Fetih.Network.RPC;
using Microsoft.EntityFrameworkCore;

public static class RealmsRepository
{
    public static async Task LoadAsync(ServerConfiguration.RealmConfiguration realmOverride = null)
    {
        using var db = new ServerDbContext();
        if (realmOverride != null && (!string.IsNullOrWhiteSpace(realmOverride.GameIPAddress) ||
            realmOverride.GamePort.HasValue || !string.IsNullOrWhiteSpace(realmOverride.RpcIPAddress) ||
            realmOverride.RpcPort.HasValue))
        {
            var target = await db.Realms.FirstOrDefaultAsync(x => x.Name == realmOverride.Name);
            if (target != null)
            {
                if (!string.IsNullOrWhiteSpace(realmOverride.GameIPAddress))
                    target.GameIPAddress = realmOverride.GameIPAddress;
                if (realmOverride.GamePort.HasValue)
                    target.GamePort = realmOverride.GamePort.Value;
                if (!string.IsNullOrWhiteSpace(realmOverride.RpcIPAddress))
                    target.RpcIPAddress = realmOverride.RpcIPAddress;
                if (realmOverride.RpcPort.HasValue)
                    target.RpcPort = realmOverride.RpcPort.Value;
                await db.SaveChangesAsync();
            }
        }

        Kernel.Realms = await db.Realms
            .Include(x => x.Authority)
            .ToDictionaryAsync(x => x.Name);

        foreach (var realm in Kernel.Realms.Values)
        {
            realm.Rpc = new RpcClient();
            var task = realm.Rpc.ConnectAsync(
                realm.RpcIPAddress, (int)realm.RpcPort, "Account Server");
        }

        if (!string.IsNullOrWhiteSpace(realmOverride?.ClientName) &&
            Kernel.Realms.TryGetValue(realmOverride.Name, out var named))
            Kernel.Realms.TryAdd(realmOverride.ClientName, named);
    }
}
