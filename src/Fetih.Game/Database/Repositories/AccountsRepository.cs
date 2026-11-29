namespace Fetih.Game.Database.Repositories;

using Fetih.Core.Database;
using Microsoft.Data.Sqlite;

// The few writes the game server makes to the account database (bans and unbans).
public static class AccountsRepository
{
    public const ushort Registered = 1, Banned = 5;

    public static ServerConfiguration.DatabaseConfiguration Configuration;

    public enum UnbanResult { Unbanned, NotBanned, UnknownAccount }

    public static async Task<bool> BanAsync(uint accountID)
    {
        await using var db = DatabaseConnection.Open(Configuration.Path);
        await using var command = new SqliteCommand("UPDATE account SET StatusID = @banned WHERE AccountID = @id", db);
        command.Parameters.AddWithValue("@banned", Banned);
        command.Parameters.AddWithValue("@id", (long)accountID);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public static Task<UnbanResult> UnbanAsync(string email) => UnbanAsync("Email", email);

    public static Task<UnbanResult> UnbanAsync(uint accountID) => UnbanAsync("AccountID", (long)accountID);

    private static async Task<UnbanResult> UnbanAsync(string column, object key)
    {
        await using var db = DatabaseConnection.Open(Configuration.Path);
        await using var update = new SqliteCommand(
            $"UPDATE account SET StatusID = @registered WHERE {column} = @key AND StatusID = @banned", db);
        update.Parameters.AddWithValue("@registered", Registered);
        update.Parameters.AddWithValue("@banned", Banned);
        update.Parameters.AddWithValue("@key", key);
        if (await update.ExecuteNonQueryAsync() > 0)
            return UnbanResult.Unbanned;

        await using var exists = new SqliteCommand($"SELECT COUNT(*) FROM account WHERE {column} = @key", db);
        exists.Parameters.AddWithValue("@key", key);
        return Convert.ToInt64(await exists.ExecuteScalarAsync()) > 0
            ? UnbanResult.NotBanned : UnbanResult.UnknownAccount;
    }
}
