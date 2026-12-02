namespace Fetih.Game.States;

using Fetih.Game.Arena;
using Fetih.Game.Flowers;
using Fetih.Game.Nobility;
using static Fetih.Game.Packets.MsgChangeName;

// One-time character rename for 810 CPs, through NameRegistrar's change-name window
// (MsgChangeName 2080). The 5619 client doesn't rename its own hero live on the reply, so
// the new name takes effect on the player's side after relogging while the database and
// server caches switch immediately.
public static class NameChange
{
    public const uint CostCPs = 810;

    public static Task QueryAsync(Client client)
    {
        var character = client.Character;
        if (character == null)
            return Task.CompletedTask;
        ushort used = character.NameChanged ? (ushort)1 : (ushort)0;
        ushort left = character.NameChanged ? (ushort)0 : (ushort)1;
        return client.SendAsync(MsgChangeName.QueryReply(used, left));
    }

    public static async Task<string> ChangeAsync(Client client, string rawName)
    {
        var character = client.Character;
        if (character == null)
            return "not_found";

        string newName = rawName?.Trim() ?? string.Empty;
        if (character.NameChanged)
        {
            Reject(character.Name, newName, "already_used");
            await Talk.NoticeAsync(client, "İsmini birden fazla değiştiremezsin!");
            await client.SendAsync(MsgChangeName.Close());
            return "already_used";
        }

        if (CharacterRules.CheckName(newName) is string nameError)
        {
            Reject(character.Name, newName, nameError);
            await Talk.NoticeAsync(client, "Geçersiz isim. Boşluksuz 4 ile 15 arası ASCII karakter kullan.");
            return nameError;
        }

        if (string.Equals(newName, character.Name, StringComparison.OrdinalIgnoreCase))
        {
            Reject(character.Name, newName, "same_name");
            await Talk.NoticeAsync(client, "İsmin değiştirilmedi!");
            return "same_name";
        }

        if (character.Jewels < CostCPs)
        {
            Reject(character.Name, newName, "no_cps");
            await Talk.NoticeAsync(client, $"İsmini değiştirmek için gereken {CostCPs} FP sende yok!");
            return "no_cps";
        }

        if (await CharactersRepository.ExistsAsync(newName))
        {
            Reject(character.Name, newName, "name_taken");
            await client.SendAsync(MsgChangeName.Duplicate());
            return "name_taken";
        }

        string oldName = character.Name;
        uint jewelsAfter = character.Jewels - CostCPs;
        try
        {
            await CharactersRepository.RenameAsync(character.CharacterID, oldName, newName, jewelsAfter, true);
        }
        catch (DbUpdateException e) when (CharactersRepository.IsDuplicateName(e))
        {
            Reject(oldName, newName, "name_taken");
            await client.SendAsync(MsgChangeName.Duplicate());
            return "name_taken";
        }

        await Progress.ChangeConquerPointsAsync(client, -CostCPs, "name_change");
        character.Rename(newName);
        character.NameChanged = true;
        Kernel.Players.Rename(client.ID, oldName, newName, client);
        await UpdateCachesAsync(client.ID, oldName, newName);

        await client.SendAsync(MsgChangeName.Success());
        await Talk.NoticeAsync(client,
            $"İsmin {newName} olarak değiştirildi. Yeni ismini görmek için çıkış yapıp tekrar gir.");

        LogEvents.For(typeof(NameChange), LogEvents.CharacterRenamed).Information(
            "{OldName} changed name to {Name} (character {CharacterId}, cost {Cost} CPs)",
            oldName, newName, character.CharacterID, CostCPs);
        return null;
    }

    // An admin's rename: free, and the player's own change stays as it was. Client is null
    // when the character is offline.
    public static async Task<string> AdminRenameAsync(Client client, DbCharacter character, string rawName, string reason)
    {
        string newName = rawName?.Trim() ?? string.Empty;
        string oldName = character.Name;
        if (CharacterRules.CheckName(newName) is string nameError)
            return nameError;
        if (newName == oldName)
            return "same_name";
        if (!string.Equals(newName, oldName, StringComparison.OrdinalIgnoreCase) && await CharactersRepository.ExistsAsync(newName))
            return "name_taken";
        try
        {
            await CharactersRepository.RenameAsync(character.CharacterID, oldName, newName, character.Jewels, character.NameChanged);
        }
        catch (DbUpdateException e) when (CharactersRepository.IsDuplicateName(e))
        {
            return "name_taken";
        }

        character.Rename(newName);
        if (client != null)
        {
            Kernel.Players.Rename(client.ID, oldName, newName, client);
            await Talk.NoticeAsync(client,
                $"İsmin {newName} olarak değiştirildi. Yeni ismini görmek için çıkış yapıp tekrar gir.");
        }
        await UpdateCachesAsync(character.CharacterID, oldName, newName);
        LogEvents.For(typeof(NameChange), LogEvents.CharacterRenamed).Information(
            "{OldName} changed name to {Name} (character {CharacterId}, {Reason})",
            oldName, newName, character.CharacterID, reason);
        return null;
    }

    private static async Task UpdateCachesAsync(uint characterID, string oldName, string newName)
    {
        foreach (var other in Kernel.Players.Values)
        {
            if (other.Character == null || other.ID == characterID)
                continue;
            if (string.Equals(other.Character.Spouse, oldName, StringComparison.OrdinalIgnoreCase))
                other.Character.Spouse = newName;
            if (other.Friends != null && other.Friends.ContainsKey(characterID))
                other.Friends[characterID] = newName;
            if (other.Enemies != null && other.Enemies.TryGetValue(characterID, out var enemy))
                other.Enemies[characterID] = (newName, enemy.Mesh);
            if (other.TradePartners != null && other.TradePartners.TryGetValue(characterID, out var partner))
                other.TradePartners[characterID] = partner with { Name = newName };
        }

        await Guilds.RenameAsync(characterID, newName);
        await Clans.RenameAsync(characterID, newName);
        Peerage.Rename(characterID, newName);
        FlowerRanking.Rename(characterID, newName);
        Qualifier.Rename(characterID, newName);
    }

    private static void Reject(string name, string requested, string reason) =>
        LogEvents.For(typeof(NameChange), LogEvents.CharacterRenameRejected).Information(
            "{Name} can't change name to {Requested}: {Reason}", name, requested, reason);
}
