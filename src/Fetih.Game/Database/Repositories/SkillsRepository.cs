namespace Fetih.Game.Database.Repositories;

using Fetih.Game.Magic;

public static class SkillsRepository
{
    public static async Task<Skills> LoadAsync(uint characterID)
    {
        using var db = new ServerDbContext();
        var spells = await db.Magics.Where(x => x.CharacterID == characterID).ToListAsync();
        var proficiencies = await db.Proficiencies.Where(x => x.CharacterID == characterID).ToListAsync();
        return new Skills(spells, proficiencies);
    }

    // For a character offline; online, the player's Skills are saved instead
    public static async Task SetSpellAsync(uint characterID, ushort type, ushort level, uint experience)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO magic (CharacterID, Type, Level, Experience, OldLevel) VALUES ({characterID}, {type}, {level}, {experience}, 0) ON CONFLICT(CharacterID, Type) DO UPDATE SET Level = excluded.Level, Experience = excluded.Experience");
    }

    public static async Task<bool> ForgetSpellAsync(uint characterID, ushort type)
    {
        using var db = new ServerDbContext();
        return await db.Magics.Where(x => x.CharacterID == characterID && x.Type == type).ExecuteDeleteAsync() > 0;
    }

    public static async Task SetProficiencyAsync(uint characterID, ushort type, ushort level, uint experience)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO proficiency (CharacterID, Type, Level, Experience) VALUES ({characterID}, {type}, {level}, {experience}) ON CONFLICT(CharacterID, Type) DO UPDATE SET Level = excluded.Level, Experience = excluded.Experience");
    }

    // Writes every skill as it is now, and deletes the spells forgotten
    public static async Task SaveAsync(uint characterID, SkillsSnapshot skills)
    {
        if (skills.Spells.Count == 0 && skills.Proficiencies.Count == 0 && skills.Forgotten.Count == 0)
            return;
        using var db = new ServerDbContext();
        using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var type in skills.Forgotten)
            await db.Database.ExecuteSqlAsync(
                $"DELETE FROM magic WHERE CharacterID = {characterID} AND Type = {type}");
        foreach (var (type, level) in skills.Spells)
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO magic (CharacterID, Type, Level, Experience, OldLevel) VALUES ({characterID}, {type}, {level.Level}, {level.Experience}, {level.OldLevel}) ON CONFLICT(CharacterID, Type) DO UPDATE SET Level = excluded.Level, Experience = excluded.Experience, OldLevel = excluded.OldLevel");
        foreach (var (type, level) in skills.Proficiencies)
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO proficiency (CharacterID, Type, Level, Experience) VALUES ({characterID}, {type}, {level.Level}, {level.Experience}) ON CONFLICT(CharacterID, Type) DO UPDATE SET Level = excluded.Level, Experience = excluded.Experience");
        await transaction.CommitAsync();
    }
}
