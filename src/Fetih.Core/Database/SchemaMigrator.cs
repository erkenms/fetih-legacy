namespace Fetih.Core.Database;

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Serilog;

public sealed class MigrationException : Exception
{
    public MigrationException(string message, Exception inner = null) : base(message, inner) { }
}

public sealed record Migration(int Id, string Name, string Sql)
{
    public string Checksum => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(this.Sql.Replace("\r\n", "\n")))).ToLowerInvariant();
}

// Brings one SQLite database file up to date. Migration 0000 is the baseline;
// subsequent migrations are sql/migrations/<server>/NNNN-name.sql.
public static class SchemaMigrator
{
    private static readonly Regex FileName = new(@"^(\d{4})-(.+)\.sql$", RegexOptions.Compiled);
    private const string Baseline = "sql/baseline.sql";
    private const string MigrationPrefix = "sql/migrations/";

    public static IReadOnlyList<Migration> Load(Assembly assembly)
    {
        string Read(string resource)
        {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new MigrationException($"Resource {resource} is missing from {assembly.GetName().Name}");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        var list = new List<Migration> { new(0, "baseline", Read(Baseline)) };
        foreach (var resource in assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(MigrationPrefix, StringComparison.Ordinal)))
            list.Add(Parse(resource[MigrationPrefix.Length..], Read(resource)));
        return Order(list);
    }

    public static IReadOnlyList<Migration> LoadFromDirectory(string baselineFile, string migrationsDirectory)
    {
        var list = new List<Migration> { new(0, "baseline", File.ReadAllText(baselineFile)) };
        if (Directory.Exists(migrationsDirectory))
            foreach (var file in Directory.GetFiles(migrationsDirectory, "*.sql"))
                list.Add(Parse(Path.GetFileName(file), File.ReadAllText(file)));
        return Order(list);
    }

    public static Migration Parse(string fileName, string sql)
    {
        var match = FileName.Match(fileName);
        if (!match.Success || match.Groups[1].Value == "0000")
            throw new MigrationException(
                $"Migration file '{fileName}' must be named NNNN-name.sql, numbered from 0001");
        return new Migration(int.Parse(match.Groups[1].Value), match.Groups[2].Value, sql);
    }

    private static IReadOnlyList<Migration> Order(List<Migration> list)
    {
        var duplicate = list.GroupBy(m => m.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
            throw new MigrationException($"Two migrations are numbered {duplicate.Key:0000}");
        return list.OrderBy(m => m.Id).ToList();
    }

    public static async Task ApplyAsync(string path, IReadOnlyList<Migration> migrations)
    {
        try
        {
            await using var db = DatabaseConnection.Open(path);
            await Run(db, path, migrations);
        }
        catch (SqliteException e)
        {
            throw new MigrationException($"Migrating {path}: {e.Message}", e);
        }
    }

    private static async Task Run(SqliteConnection db, string path, IReadOnlyList<Migration> migrations)
    {
        await Execute(db, """
            CREATE TABLE IF NOT EXISTS `schema_migrations` (
                `id` INTEGER PRIMARY KEY,
                `name` TEXT NOT NULL,
                `checksum` TEXT NOT NULL,
                `applied_at` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            )
            """);

        var applied = new Dictionary<int, string>();
        await using (var reader = await new SqliteCommand("SELECT id, checksum FROM schema_migrations", db)
            .ExecuteReaderAsync())
            while (await reader.ReadAsync())
                applied[reader.GetInt32(0)] = reader.GetString(1);

        foreach (var migration in migrations)
            if (applied.TryGetValue(migration.Id, out var checksum) && checksum != migration.Checksum)
                throw new MigrationException(
                    $"Migration {migration.Id:0000}-{migration.Name} was already applied to {path}, " +
                    "but its file has changed since. Restore the file and add a new migration instead.");

        foreach (var migration in migrations.Where(m => !applied.ContainsKey(m.Id)))
        {
            Log.Information("Applying migration {Id}-{Name} to {Path}",
                migration.Id.ToString("0000"), migration.Name, path);
            await using var tx = await db.BeginTransactionAsync();
            foreach (var statement in Split(migration.Sql))
            {
                try
                {
                    await using var cmd = new SqliteCommand(statement, db, (SqliteTransaction)tx);
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqliteException e)
                {
                    throw new MigrationException(
                        $"Migration {migration.Id:0000}-{migration.Name} failed on {path}: {e.Message}\n" +
                        $"Failed statement: {statement}", e);
                }
            }

            await using (var rec = new SqliteCommand(
                "INSERT INTO schema_migrations (id, name, checksum) VALUES (@id, @name, @checksum)",
                db, (SqliteTransaction)tx))
            {
                rec.Parameters.AddWithValue("@id", migration.Id);
                rec.Parameters.AddWithValue("@name", migration.Name);
                rec.Parameters.AddWithValue("@checksum", migration.Checksum);
                await rec.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
    }

    public static IEnumerable<string> Split(string sql)
    {
        var statement = new StringBuilder();
        int i = 0;
        while (i < sql.Length)
        {
            char c = sql[i];
            if (c == '\'' || c == '"' || c == '`')
            {
                int start = i++;
                while (i < sql.Length && sql[i] != c)
                {
                    if (sql[i] == '\\' && c != '`') i++;
                    i++;
                }
                i = Math.Min(i + 1, sql.Length);
                statement.Append(sql, start, i - start);
            }
            else if (c == '#' || (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-'
                && (i + 2 >= sql.Length || char.IsWhiteSpace(sql[i + 2]))))
            {
                while (i < sql.Length && sql[i] != '\n') i++;
            }
            else if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? sql.Length : end + 2;
                if (i + 2 < sql.Length && sql[i + 2] == '!')
                    statement.Append(sql, i, end - i);
                i = end;
            }
            else if (c == ';')
            {
                i++;
                var text = statement.ToString().Trim();
                if (text.Length > 0) yield return text;
                statement.Clear();
            }
            else
            {
                statement.Append(c);
                i++;
            }
        }
        var last = statement.ToString().Trim();
        if (last.Length > 0) yield return last;
    }

    private static async Task Execute(SqliteConnection db, string sql) =>
        await new SqliteCommand(sql, db).ExecuteNonQueryAsync();
}
