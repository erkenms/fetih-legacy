namespace Fetih.Core.Tests;

using Fetih.Core.Database;
using Microsoft.Data.Sqlite;
using Xunit;

public class DatabaseConnectionTests
{
    [Fact]
    public void Build_SetsDataSourceAndPooling()
    {
        var cs = DatabaseConnection.Build("/var/lib/fetih/game.db");
        var parsed = new SqliteConnectionStringBuilder(cs);

        Assert.Equal("/var/lib/fetih/game.db", parsed.DataSource);
        Assert.Equal(SqliteOpenMode.ReadWriteCreate, parsed.Mode);
        Assert.True(parsed.Pooling);
        Assert.True(parsed.DefaultTimeout >= 5);
    }

    [Fact]
    public void ResolvePath_ResolvesRelativeToBaseDirectory()
    {
        var resolved = DatabaseConnection.ResolvePath("game.db");
        Assert.True(Path.IsPathRooted(resolved));
        Assert.EndsWith("game.db", resolved);
    }
}
