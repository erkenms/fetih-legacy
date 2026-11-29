using System.Net.Sockets;
using Fetih.Core.Logging;
using Fetih.Shared.Models.Admin;
using Fetih.Web;
using Fetih.Web.Accounts;
using Fetih.Web.Audit;
using Fetih.Web.Auth;
using Fetih.Web.Features.Analytics;
using Fetih.Web.Features.Board;
using Fetih.Web.Features.Broadcasts;
using Fetih.Web.Features.Catalogs;
using Fetih.Web.Features.Items;
using Fetih.Web.Features.Players;
using Fetih.Web.Features.PublicAccount;
using Fetih.Web.Features.PublicSite;
using Fetih.Web.Features.Server;
using Fetih.Web.Game;
using Fetih.Web.Pages;
using Fetih.Web.Pages.Shared;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Serilog;
using StreamJsonRpc;

if (args.Length >= 1 && args[0] == "shutdown-game")
{
    if (args.Length < 4 || !int.TryParse(args[2], out int port) || !int.TryParse(args[3], out int seconds))
    {
        Console.Error.WriteLine("Usage: Fetih.Web shutdown-game <host> <port> <seconds> [reason]");
        return 2;
    }

    string host = args[1];
    string? reason = args.Length >= 5 ? string.Join(' ', args[4..]) : null;
    using var client = new TcpClient();
    await client.ConnectAsync(host, port);
    await using var stream = client.GetStream();
    using var rpc = JsonRpc.Attach(stream);
    await rpc.InvokeAsync("Connected", ["Deploy"]);
    var result = await rpc.InvokeAsync<AdminResult>("StartShutdown",
        [new ShutdownArgs { ActorAccountID = 0, Mode = ShutdownMode.Restart, Seconds = seconds, Reason = reason }]);
    Console.WriteLine(result.Ok ? $"Shutdown scheduled ({seconds}s)" : $"Shutdown failed: {result.Error}");
    return result.Ok ? 0 : 1;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Fetih.Web.config"), optional: false)
    .AddEnvironmentVariables("FETIH_WEB_")
    .AddCommandLine(args);

var config = builder.Configuration.Get<WebConfiguration>() ?? new WebConfiguration();
LogSetup.Configure("web", config.Logging);
builder.Logging.ClearProviders();
builder.Logging.AddSerilog(Log.Logger);
if (!config.Valid)
{
    Log.Error("Invalid web configuration: Database and AccountDatabase are required");
    Log.CloseAndFlush();
    return 1;
}

Fetih.Account.Database.ServerDbContext.Configuration = new()
{
    Hostname = config.AccountDatabase.Hostname,
    Schema = config.AccountDatabase.Schema,
    Username = config.AccountDatabase.Username,
    Password = config.AccountDatabase.Password,
};
Fetih.Game.Database.ServerDbContext.Configuration = new()
{
    Hostname = config.Database.Hostname,
    Schema = config.Database.Schema,
    Username = config.Database.Username,
    Password = config.Database.Password,
};

builder.WebHost.UseUrls(config.Web.Urls);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddSingleton(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddDbContextFactory<WebDbContext>(options => options.UseMySql(
    config.Database.ConnectionString, MySqlServerVersion.LatestSupportedServerVersion));

builder.Services.AddSingleton<AccountStore>();
builder.Services.AddSingleton<AuditLog>();
builder.Services.AddSingleton<GameRpc>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GameRpc>());
builder.Services.AddWebAuth(config);
builder.Services.AddSingleton<SignIn>();

// Features
builder.Services.AddOptions<PublicAccountOptions>().BindConfiguration("PublicAccount");
builder.Services.AddHttpClient("captcha");
builder.Services.AddHttpClient("news", c => c.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddSingleton<ICaptchaVerifier, HttpCaptchaVerifier>();
builder.Services.AddSingleton<PublicAccountService>();
builder.Services.AddSingleton<GitNewsService>();
builder.Services.AddSingleton<PublicSiteService>();
builder.Services.AddSingleton<ItemCatalog>();
builder.Services.AddSingleton<CatalogStore>();
builder.Services.AddSingleton<PickerSearch>();
builder.Services.AddSingleton<PlayerService>();
builder.Services.AddSingleton<AdminAnalyticsService>();
builder.Services.AddSingleton<ServerControlService>();
builder.Services.AddSingleton<BoardService>();
builder.Services.AddSingleton<BroadcastService>();
builder.Services.AddSingleton<AnnouncementScheduler>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AnnouncementScheduler>());

builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(options =>
    options.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(
        System.Text.Unicode.UnicodeRanges.All));
builder.Services.Configure<RouteOptions>(options => options.LowercaseUrls = true);
builder.Services.AddRazorPages(options =>
        options.Conventions.AuthorizeFolder("/Admin", Permissions.Policy(Permission.AdminArea)))
    .AddMvcOptions(options => options.Filters.Add<PageChecks>());

if (config.Web.ForwardedHeaders)
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

var app = builder.Build();
if (config.Web.ForwardedHeaders)
    app.UseForwardedHeaders();

app.UseExceptionHandler("/hata/500");
app.UseStatusCodePagesWithReExecute("/hata/{0}");

string? assets = WebConfiguration.PathsSection.Resolve(config.Paths.AssetsDirectory);
if (assets != null)
{
    Directory.CreateDirectory(assets);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(assets),
        RequestPath = "/assets",
    });
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", async (IDbContextFactory<WebDbContext> factory, GameRpc game) =>
{
    static async Task<bool> ProbeAsync(Func<Task<bool>> f) { try { return await f(); } catch { return false; } }
    await using var db = await factory.CreateDbContextAsync();
    bool gameDb = await ProbeAsync(() => db.Database.CanConnectAsync());
    bool accDb = await ProbeAsync(async () => { await using var a = new Fetih.Account.Database.ServerDbContext(); return await a.Database.CanConnectAsync(); });
    string[] down = [.. gameDb ? [] : new[] { "game database" }, .. accDb ? [] : new[] { "account database" }, .. game.Connected ? [] : new[] { "game server" }];
    return down.Length == 0 ? Results.Text("ok") : Results.Text("down: " + string.Join(", ", down), statusCode: StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

app.MapRazorPages();

LogEvents.For<WebConfiguration>(WebEvents.Start).Information("Web listening on {Urls}", config.Web.Urls);
await app.RunAsync();
return 0;

public partial class Program;
