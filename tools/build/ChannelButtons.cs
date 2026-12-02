using System.Buffers.Binary;
using SkiaSharp;

// The chat channel buttons (DlgTalk: Button50-55, Main3_FamilyBtn, Main3_WorldBtn, ad_channel)
// are 5619 images with English words that fo_3105 never translated (it did its chat log's and
// channel picker's). All nine are one button with a word on it, so each look (normal,
// selected, greyed) gets one blank button, taken from the Talk buttons with their words
// removed, and the Turkish word is drawn on it in the colours the English one had.
static class ChannelButtons {
    static readonly (string Word, string[] Frames)[] Buttons = [
        ("Konuş", ["data/main/TalkBtnG.dds", "data/main/TalkBtnGClick.dds"]),
        ("Fsld", ["data/main/TalkBtnS.dds", "data/main/TalkBtnSClick.dds"]),
        ("Takım", ["data/main/TalkBtnD.dds", "data/main/TalkBtnDClick.dds"]),
        ("Lonca", ["data/main/TalkBtnB.dds", "data/main/TalkBtnBClick.dds"]),
        ("Dost", ["data/main/TalkBtnH.dds", "data/main/TalkBtnHClick.dds"]),
        ("GM", ["data/main/TalkBtnF.dds", "data/main/TalkBtnFClick.dds"]),
        ("Klan", ["data/main/FamilyBtnNormal.dds", "data/main/FamilyBtnEmboss.dds", "data/main/FamilyBtnClick.dds"]),
        ("Dünya", ["data/Main/WorldBtnNormal.dds", "data/Main/WorldBtnEmboss.dds", "data/Main/WorldBtnClick.dds"]),
        ("Yayın", ["data/main/ad_channel.dds", "data/main/ad_channelClick.dds"]),
    ];

    // Frames that look alike: normal, selected (cyan), greyed
    static int Look(string path) =>
        path.EndsWith("FamilyBtnClick.dds") || path.EndsWith("WorldBtnClick.dds") ? 2
        : path.Contains("Click") || path.Contains("Emboss") ? 1 : 0;

    // Where the word is drawn, inside the frame: x 4-42, y 4-18 of the 46x22 button
    const int Left = 4, Top = 4, Right = 43, Bottom = 19;

    // By name where the system lists fonts (macOS, Windows); Linux's SkiaSharp NoDependencies
    // can't, so the file deploy/sources.sh installs there
    static SKTypeface? TimesNewRoman() {
        var named = SKTypeface.FromFamilyName("Times New Roman");
        if (named?.FamilyName == "Times New Roman")
            return named;
        named?.Dispose();
        var file = new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/fonts/Times New Roman.ttf"),
            "/System/Library/Fonts/Supplemental/Times New Roman.ttf",
        }.FirstOrDefault(File.Exists);
        return file != null ? SKTypeface.FromFile(file) : null;
    }

    public static Dictionary<string, byte[]> Build(ClientFiles client) {
        using var typeface = TimesNewRoman()
            ?? throw new InvalidDataException("Channel buttons need the Times New Roman font");

        var frames = new Dictionary<string, Rgba>();
        foreach (var path in Buttons.SelectMany(b => b.Frames))
            frames[path] = Dds.Decode(client.Read(path) ?? throw new InvalidDataException($"No {path} in the client"));
        var masks = frames.ToDictionary(f => f.Key, f => WordMask(f.Value));

        // The Talk buttons' own frames make the blanks; ad_channel has a glow behind its word
        // and the greyed look only exists for Klan and Dünya
        var blanks = new Rgba[3];
        var colours = new (SKColor, SKColor?)[3];
        for (var look = 0; look < 3; look++) {
            var sources = frames.Keys.Where(p => Look(p) == look && (look == 2 || p.Contains("TalkBtn"))).ToList();
            blanks[look] = Blank(sources.Select(p => (frames[p], masks[p])).ToList());
            colours[look] = Colours(frames[sources[0]], masks[sources[0]], look);
        }

        var built = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, paths) in Buttons)
            foreach (var path in paths) {
                var look = Look(path);
                built[path] = WriteDds(Draw(blanks[look], word, typeface, colours[look].Item1, colours[look].Item2));
            }
        return built;
    }

    // Pixels of the word and its shadow: those far from their row's usual colour, and their neighbours
    static bool[] WordMask(Rgba image) {
        var far = new bool[image.Width * image.Height];
        for (var y = Top; y < Bottom; y++) {
            var row = Enumerable.Range(Left, Right - Left).Select(x => Luma(image, x, y)).Order().ToList();
            var usual = row[row.Count / 2];
            for (var x = Left; x < Right; x++)
                far[y * image.Width + x] = Math.Abs(Luma(image, x, y) - usual) > 45;
        }
        var mask = new bool[far.Length];
        for (var y = Top; y < Bottom; y++)
            for (var x = Left; x < Right; x++)
                for (var dy = -1; dy <= 1 && !mask[y * image.Width + x]; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                        if (far[(y + dy) * image.Width + x + dx] && y + dy >= Top && y + dy < Bottom && x + dx >= Left && x + dx < Right)
                            mask[y * image.Width + x] = true;
        return mask;
    }

    // The word's colour and its shadow's: on the selected look a dark word without shadow,
    // otherwise a light word with a dark shadow. Each is the mean of the strongest tenth.
    static (SKColor Ink, SKColor? Shadow) Colours(Rgba image, bool[] mask, int look) {
        var word = Enumerable.Range(0, mask.Length).Where(i => mask[i]).OrderBy(i => Luma(image, i % image.Width, i / image.Width)).ToList();
        var dark = Mean(image, word.Take(Math.Max(1, word.Count / 10)));
        var light = Mean(image, word.Skip(word.Count * 9 / 10));
        return look == 1 ? (dark, null) : (light, dark);
    }

    static SKColor Mean(Rgba image, IEnumerable<int> pixels) {
        var list = pixels.ToList();
        int Channel(int c) => (int)list.Average(i => image.Pixels[i * 4 + c]);
        return new SKColor((byte)Channel(0), (byte)Channel(1), (byte)Channel(2));
    }

    // A button without its word: each pixel is the median of the sources where it isn't word,
    // or else its row's nearest such pixels on both sides
    static Rgba Blank(List<(Rgba Image, bool[] Mask)> sources) {
        var first = sources[0].Image;
        var pixels = (byte[])first.Pixels.Clone();
        var hole = new bool[first.Width * first.Height];
        for (var i = 0; i < hole.Length; i++) {
            var free = sources.Where(s => !s.Mask[i]).Select(s => s.Image.Pixels.AsSpan(i * 4, 4).ToArray())
                .OrderBy(p => p[0] * 299 + p[1] * 587 + p[2] * 114).ToList();
            if (free.Count == 0)
                hole[i] = true;
            else
                free[free.Count / 2].CopyTo(pixels, i * 4);
        }
        for (var y = Top; y < Bottom; y++)
            for (var x = Left; x < Right; x++) {
                var i = y * first.Width + x;
                if (!hole[i])
                    continue;
                int l = x, r = x;
                while (l > Left && hole[y * first.Width + l]) l--;
                while (r < Right - 1 && hole[y * first.Width + r]) r++;
                var t = r == l ? 0 : (double)(x - l) / (r - l);
                for (var c = 0; c < 4; c++)
                    pixels[i * 4 + c] = (byte)(pixels[(y * first.Width + l) * 4 + c] * (1 - t) + pixels[(y * first.Width + r) * 4 + c] * t);
            }
        return first with { Pixels = pixels };
    }

    static Rgba Draw(Rgba blank, string word, SKTypeface typeface, SKColor ink, SKColor? shadow) {
        var info = new SKImageInfo(blank.Width, blank.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        System.Runtime.InteropServices.Marshal.Copy(blank.Pixels, 0, bitmap.GetPixels(), blank.Pixels.Length);
        using (var canvas = new SKCanvas(bitmap)) {
            using var font = new SKFont(typeface, 15) { Edging = SKFontEdging.Antialias, Subpixel = true };
            var width = font.MeasureText(word);
            var room = Right - Left - 3;
            if (width > room)
                font.ScaleX = room / width;
            width = font.MeasureText(word);
            var x = Left + (Right - Left - width) / 2;
            const float baseline = 16;
            canvas.ClipRect(new SKRect(Left, Top - 1, Right, Bottom));
            using var paint = new SKPaint { IsAntialias = true };
            if (shadow is { } s) {
                paint.Color = s;
                canvas.DrawText(word, x + 1, baseline + 1, font, paint);
            }
            paint.Color = ink;
            canvas.DrawText(word, x, baseline, font, paint);
        }
        var pixels = new byte[blank.Pixels.Length];
        System.Runtime.InteropServices.Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        // Drawing never changes transparency: keep the frame's
        for (var i = 3; i < pixels.Length; i += 4)
            pixels[i] = blank.Pixels[i];
        return blank with { Pixels = pixels };
    }

    static int Luma(Rgba image, int x, int y) {
        var i = (y * image.Width + x) * 4;
        return (image.Pixels[i] * 299 + image.Pixels[i + 1] * 587 + image.Pixels[i + 2] * 114) / 1000;
    }

    // Uncompressed A8R8G8B8, one mip level
    public static byte[] WriteDds(Rgba image) {
        var data = new byte[128 + image.Pixels.Length];
        var h = data.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(h, 0x20534444);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], 124);
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], 0x100F);
        BinaryPrimitives.WriteInt32LittleEndian(h[12..], image.Height);
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(h[20..], image.Width * 4);
        BinaryPrimitives.WriteInt32LittleEndian(h[76..], 32);
        BinaryPrimitives.WriteInt32LittleEndian(h[80..], 0x41);
        BinaryPrimitives.WriteInt32LittleEndian(h[88..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(h[92..], 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(h[96..], 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(h[100..], 0x000000FF);
        BinaryPrimitives.WriteUInt32LittleEndian(h[104..], 0xFF000000);
        BinaryPrimitives.WriteInt32LittleEndian(h[108..], 0x1000);
        for (var i = 0; i < image.Pixels.Length; i += 4) {
            data[128 + i] = image.Pixels[i + 2];
            data[128 + i + 1] = image.Pixels[i + 1];
            data[128 + i + 2] = image.Pixels[i];
            data[128 + i + 3] = image.Pixels[i + 3];
        }
        return data;
    }
}
