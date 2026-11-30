namespace Fetih.Game.Database.Repositories;

public static class TasksRepository
{
    public static async Task<List<DbTask>> LoadAsync(uint characterID)
    {
        using var db = new ServerDbContext();
        return await db.Tasks.AsNoTracking().Where(x => x.CharacterID == characterID).ToListAsync();
    }

    public static async Task SaveAsync(DbTask row)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync(
            $@"INSERT INTO task (CharacterID, TaskID, Status, Counter1, Counter2, Counter3, Counter4, Counter5, Counter6, Counter7, AcceptedAt, EndsAt)
            VALUES ({row.CharacterID}, {row.TaskID}, {row.Status}, {row.Counter1}, {row.Counter2}, {row.Counter3}, {row.Counter4},
                    {row.Counter5}, {row.Counter6}, {row.Counter7}, {row.AcceptedAt}, {row.EndsAt})
            ON CONFLICT(CharacterID, TaskID) DO UPDATE SET
                Status = excluded.Status,
                Counter1 = excluded.Counter1, Counter2 = excluded.Counter2, Counter3 = excluded.Counter3,
                Counter4 = excluded.Counter4, Counter5 = excluded.Counter5, Counter6 = excluded.Counter6,
                Counter7 = excluded.Counter7,
                AcceptedAt = excluded.AcceptedAt,
                EndsAt = excluded.EndsAt");
    }

    public static async Task DeleteAsync(uint characterID, uint taskID)
    {
        using var db = new ServerDbContext();
        await db.Tasks.Where(x => x.CharacterID == characterID && x.TaskID == taskID).ExecuteDeleteAsync();
    }

    // The characters the player has spoken to
    public static async Task<List<uint>> LoadMetAsync(uint characterID)
    {
        using var db = new ServerDbContext();
        return await db.Database.SqlQuery<uint>($"SELECT NpcID AS Value FROM npc_met WHERE CharacterID = {characterID}").ToListAsync();
    }

    public static async Task SaveMetAsync(uint characterID, uint npcID)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO npc_met (CharacterID, NpcID) VALUES ({characterID}, {npcID})");
    }
}
