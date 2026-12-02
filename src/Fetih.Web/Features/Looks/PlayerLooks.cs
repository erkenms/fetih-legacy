namespace Fetih.Web.Features.Looks;

using System.Collections.Concurrent;
using System.Globalization;
using Fetih.Game.Items;
using Fetih.Web.Features.Characters;

// A player's look as a picture, drawn by the asset build's PlayerLook from assets/players/.
// The URL names the whole look, so a picture is cached by it. It is an animated PNG of the
// standing motion, as the client's equipment page loops it. Every picture is the same frame,
// the role standing on its bottom middle at one model unit to a pixel; what sticks out is cut.
public sealed class PlayerLooks : IDisposable
{
    private const int CacheLimit = 200;
    // The client's frame time for standing (C3DRoleDataX::GetActionTimeInterval: actions
    // 100-103 66 ms, others 33), which the equipment page loops its figure at
    private const int FrameTime = 66;
    public const int Width = 104, Height = 196, Feet = 6;

    private readonly string? root;
    private readonly Lock loading = new();
    private ClientFiles? files;
    private PlayerLook? looks;
    private readonly ConcurrentDictionary<string, byte[]?> cache = new();
    private readonly SemaphoreSlim drawing = new(2);

    public PlayerLooks(WebConfiguration config)
    {
        var assets = WebConfiguration.PathsSection.Resolve(config.Paths.AssetsDirectory);
        this.root = assets != null ? Path.Combine(assets, "players") : null;
    }

    // Looked for again while missing: the asset sync may land after the web starts
    private PlayerLook? Looks()
    {
        lock (this.loading)
        {
            if (this.looks == null && this.root != null && File.Exists(Path.Combine(this.root, "ini", "armor.ini")))
            {
                this.files = new ClientFiles(this.root);
                this.looks = new PlayerLook(this.files.Read);
            }
            return this.looks;
        }
    }

    // Direction is the client's 0-7, 7 facing the viewer
    public record Gear(uint Mesh, uint Hair, uint Armor, byte ArmorColor, uint Head, byte HeadColor,
        uint Garment, uint Right, uint Left, byte LeftColor = 0, int Direction = PlayerLook.DefaultDirection);

    public static string Url(Gear gear) => string.Create(CultureInfo.InvariantCulture,
        $"/look/player.png?mesh={gear.Mesh}&hair={gear.Hair}&armor={gear.Armor}&armorColor={gear.ArmorColor}" +
        $"&head={gear.Head}&headColor={gear.HeadColor}&garment={gear.Garment}&right={gear.Right}&left={gear.Left}&leftColor={gear.LeftColor}&dir={gear.Direction}");

    // The character as it stands, with what it wears
    public static string Url(CharacterDetailResponse ch)
    {
        CharacterItemEntry? Worn(ItemPosition position) => ch.Equipment.FirstOrDefault(i => i.Position == (byte)position);
        var head = Worn(ItemPosition.Headwear);
        var armor = Worn(ItemPosition.Armor);
        var left = Worn(ItemPosition.LeftHand);
        return Url(new Gear(ch.Mesh, ch.Hairstyle, armor?.TypeId ?? 0, armor?.Color ?? 0, head?.TypeId ?? 0, head?.Color ?? 0,
            Worn(ItemPosition.Garment)?.TypeId ?? 0, Worn(ItemPosition.RightHand)?.TypeId ?? 0, left?.TypeId ?? 0, left?.Color ?? 0));
    }

    public async Task<byte[]?> PngAsync(Gear gear, CancellationToken ct)
    {
        if (gear.Direction is < 0 or > 7)
            return null;
        if (this.Looks() is not { } looks)
            return null;
        var key = Url(gear);
        if (this.cache.TryGetValue(key, out var cached))
            return cached;
        await this.drawing.WaitAsync(ct);
        try
        {
            if (this.cache.TryGetValue(key, out cached))
                return cached;
            var frames = looks.Animate(new PlayerLook.Gear(gear.Mesh, gear.Hair, gear.Armor, gear.ArmorColor,
                gear.Head, gear.HeadColor, gear.Garment, gear.Right, gear.Left, gear.LeftColor), gear.Direction);
            var png = frames.Count > 0 ? Images.Apng(frames.Select(d => Frame(d.Image, d.X, d.Y)).ToList(), FrameTime) : null;
            if (this.cache.Count >= CacheLimit)
                this.cache.Clear();
            this.cache[key] = png;
            return png;
        }
        finally
        {
            this.drawing.Release();
        }
    }

    private static Rgba Frame(Rgba image, int x, int y)
    {
        var framed = new byte[Width * Height * 4];
        int left = Width / 2 - x, top = Height - Feet - y;
        for (var row = 0; row < image.Height; row++)
        {
            var to = top + row;
            if (to < 0 || to >= Height)
                continue;
            int from = Math.Max(0, -left), until = Math.Min(image.Width, Width - left);
            if (from < until)
                image.Pixels.AsSpan((row * image.Width + from) * 4, (until - from) * 4)
                    .CopyTo(framed.AsSpan((to * Width + left + from) * 4));
        }
        return new Rgba(Width, Height, framed);
    }

    public void Dispose()
    {
        this.files?.Dispose();
        this.drawing.Dispose();
    }
}
