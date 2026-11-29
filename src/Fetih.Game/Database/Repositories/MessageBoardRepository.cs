namespace Fetih.Game.Database.Repositories;

public static class MessageBoardRepository
{
    public static async Task<List<DbMessageBoard>> LoadAsync()
    {
        using var db = new ServerDbContext();
        return await db.MessageBoard.AsNoTracking().ToListAsync();
    }

    public static async Task SaveAsync(ushort channel, uint characterID, uint syndicateID,
        string authorName, string message, DateTime postedAt)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync(
            $@"INSERT INTO message_board (Channel, CharacterID, SyndicateID, AuthorName, Message, PostedAt)
            VALUES ({channel}, {characterID}, {syndicateID}, {authorName}, {message}, {postedAt})
            ON CONFLICT(Channel, CharacterID) DO UPDATE SET
                SyndicateID = excluded.SyndicateID,
                AuthorName = excluded.AuthorName,
                Message = excluded.Message,
                PostedAt = excluded.PostedAt");
    }

    public static async Task DeleteAsync(ushort channel, uint characterID)
    {
        using var db = new ServerDbContext();
        await db.Database.ExecuteSqlAsync(
            $"DELETE FROM message_board WHERE Channel = {channel} AND CharacterID = {characterID}");
    }
}
