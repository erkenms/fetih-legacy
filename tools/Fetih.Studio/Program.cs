using Fetih.Web;
using Fetih.Web.Audit;
using Fetih.Web.Features.Catalogs;
using Fetih.Web.Features.Changes;
using Fetih.Web.Features.ClientText;
using Fetih.Web.Features.DataEdit;
using Fetih.Web.Features.Items;
using Fetih.Web.Features.Looks;
using Fetih.Web.Features.MapEdit;
using Fetih.Web.Features.Maps;
using Fetih.Web.Features.MonsterEdit;
using Fetih.Web.Features.NpcDialogs;
using Fetih.Web.Game;
using Fetih.Web.Pages.Shared;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Fetih.Studio.config"), optional: false)
    .AddEnvironmentVariables("FETIH_STUDIO_")
    .AddCommandLine(args);

var config = builder.Configuration.Get<WebConfiguration>() ?? new WebConfiguration();
builder.WebHost.UseUrls(config.Web.Urls);
builder.WebHost.UseStaticWebAssets();

builder.Services.AddSingleton(config);
builder.Services.AddSingleton<AuditLog>();
builder.Services.AddSingleton<ClientFiles>();
builder.Services.AddSingleton<GameRpc>();
builder.Services.AddSingleton<ItemCatalog>();
builder.Services.AddSingleton<CatalogStore>();
builder.Services.AddSingleton<LookStore>();
builder.Services.AddSingleton<PickerSearch>();
builder.Services.AddSingleton<MapDataStore>();
builder.Services.AddSingleton<MapTileService>();
builder.Services.AddSingleton<NpcDialogsStore>();
builder.Services.AddSingleton<MapEditService>();
builder.Services.AddSingleton<MonsterDataService>();
builder.Services.AddSingleton<DataEditService>();
builder.Services.AddSingleton<GitDataService>();
builder.Services.AddSingleton<ClientTextStore>();

builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(options =>
    options.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(
        System.Text.Unicode.UnicodeRanges.All));
builder.Services.Configure<RouteOptions>(options => options.LowercaseUrls = true);
builder.Services.AddRazorPages();

var app = builder.Build();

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

// Shared site.css, admin.css, images, fonts, htmx and site.js come straight from Fetih.Web
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
        Path.GetFullPath("../../../../../src/Fetih.Web/wwwroot", AppContext.BaseDirectory)),
});
app.UseRouting();

// Tile endpoint used by Leaflet map viewer/editor
app.MapGet("/assets/maps/tiles/{key}/{layer}/{z:int}/{x:int}/{y:int}.webp",
    async (string key, string layer, int z, int x, int y, MapTileService tiles, HttpResponse response) =>
    {
        var bytes = await tiles.GetTileAsync(key, layer, z, x, y);
        if (bytes == null)
            return Results.NotFound();
        response.Headers.CacheControl = "public, max-age=86400";
        return Results.File(bytes, "image/webp");
    });

app.MapRazorPages();

Console.WriteLine($"Fetih Studio listening on {config.Web.Urls}");
await app.RunAsync();
