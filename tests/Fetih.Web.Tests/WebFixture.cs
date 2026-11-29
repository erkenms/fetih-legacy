namespace Fetih.Web.Tests;

using Fetih.Account.Database.Repositories;
using Fetih.Core.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

// The web app against its own SQLite copy of both schemas, migrated from sql/, with one player
// account. Tests add other accounts with the account server's code.
public sealed class WebFixture : IAsyncLifetime
{
    private readonly string TempDir = Path.Combine(Path.GetTempPath(), "fetih-web-tests-" + Guid.NewGuid().ToString("N")[..8]);
    public string AccountDbPath => Path.Combine(this.TempDir, "account.db");
    public string GameDbPath => Path.Combine(this.TempDir, "game.db");
    public string LogsDbPath => Path.Combine(this.TempDir, "logs.db");
    public WebApplicationFactory<Program> Factory { get; private set; }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(this.TempDir);
        await this.LoadSchemaAsync("account", this.AccountDbPath);
        await this.LoadSchemaAsync("game", this.GameDbPath);

        var settings = new Dictionary<string, string>
        {
            ["Database:Path"] = this.GameDbPath,
            ["AccountDatabase:Path"] = this.AccountDbPath,
            ["Web:LoginAttemptsPerMinute"] = "1000",
            ["PublicAccount:RegisterAttemptsPerMinute"] = "1000",
            ["PublicAccount:PasswordChangesPerMinute"] = "1000",
            // Nothing listens there, so the game server counts as offline
            ["GameRpc:Port"] = "1",
            ["Paths:AssetsDirectory"] = "",
            ["Logging:DatabasePath"] = this.LogsDbPath,
        };
        foreach (var (key, value) in settings)
            Environment.SetEnvironmentVariable("FETIH_WEB_" + key.Replace(":", "__"), value);
        this.Factory = new WebApplicationFactory<Program>();
        _ = this.Factory.Server;
        await this.CreateAccountAsync(Player, PlayerPassword, authority: 1);
    }

    public async Task DisposeAsync()
    {
        await this.Factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(this.TempDir))
                Directory.Delete(this.TempDir, recursive: true);
        }
        catch { }
    }

    private static string SqlRoot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Fetih.slnx")))
            root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar))
                ?? throw new InvalidOperationException("Can't find Fetih.slnx");
        return Path.Combine(root, "sql");
    }

    private Task LoadSchemaAsync(string server, string dbPath) =>
        SchemaMigrator.ApplyAsync(dbPath,
            SchemaMigrator.LoadFromDirectory(
                Path.Combine(SqlRoot(), $"fetih_{server}.sql"), Path.Combine(SqlRoot(), "migrations", server)));

    public const string Player = "oyuncu@fetihoyun.com";
    public const string PlayerPassword = "hunter2";

    public Task<string> CreateAccountAsync(ushort authority, ushort status = 2) =>
        this.CreateAccountAsync($"web{Guid.NewGuid():N}"[..12] + "@test.local", "secret1", authority, status);

    private async Task<string> CreateAccountAsync(string email, string password, ushort authority, ushort status = 2)
    {
        var (account, error) = await AccountsRepository.CreateAsync(email, password);
        Assert.Null(error);
        await using var db = DatabaseConnection.Open(this.AccountDbPath);
        await using var command = new SqliteCommand(
            "UPDATE account SET AuthorityID = @a, StatusID = @s WHERE AccountID = @id", db);
        command.Parameters.AddWithValue("@a", authority);
        command.Parameters.AddWithValue("@s", status);
        command.Parameters.AddWithValue("@id", account.AccountID);
        await command.ExecuteNonQueryAsync();
        return email;
    }

    // A client that signs in through the sign-in panel and doesn't follow redirects, for page tests
    public async Task<HttpClient> SignInAsync(string username, string password)
    {
        var client = this.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await PostFormAsync(client, "/giris", new() { ["kullanici"] = username, ["sifre"] = password });
        AssertSignedIn(response);
        return client;
    }

    // A sign-in redirects either way; only a good one sets the session cookie
    public static void AssertSignedIn(HttpResponseMessage response)
    {
        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fetih.session="));
    }

    // Opens the page for its anti-forgery token, then posts the form to url (a page handler).
    // /giris has no page: its form is the sign-in panel on every public page.
    public static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string url,
        Dictionary<string, string> fields)
    {
        string path = url.Split('?')[0];
        string page = await client.GetStringAsync(path == "/giris" ? "/" : path);
        var token = System.Text.RegularExpressions.Regex.Match(page,
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");
        Assert.True(token.Success, "No anti-forgery token on " + url);
        fields["__RequestVerificationToken"] = token.Groups[1].Value;
        return await client.PostAsync(url, new FormUrlEncodedContent(fields));
    }
}

[CollectionDefinition(Name)]
public class WebCollection : ICollectionFixture<WebFixture>
{
    public const string Name = "web";
}
