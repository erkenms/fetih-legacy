namespace Fetih.Core.Database;

using Microsoft.Data.Sqlite;

public static class DatabaseConnection
{
    public static string ResolvePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Database path is required.", nameof(path));
        return Path.GetFullPath(path, AppContext.BaseDirectory);
    }

    public static string Build(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = ResolvePath(path),
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
        }.ToString();

    public static SqliteConnection Open(string path)
    {
        string full = ResolvePath(path);
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var conn = new SqliteConnection(Build(full));
        conn.Open();
        ApplyPragmas(conn);
        return conn;
    }

    public static void ApplyPragmas(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA busy_timeout = 5000;";
        cmd.ExecuteNonQuery();
    }
}
