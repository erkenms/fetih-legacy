using SkiaSharp;

// The site's tiling textures (textures/*.jpg), drawn from noise. Every octave has a whole
// number of periods across the tile, so the tiles wrap with no seam and no mirroring.
// Colors are the ones in docs/web-style.md.
static class Textures
{
    // Raise when a texture's look changes.
    const string Version = "1";

    public static void Build(Output output)
    {
        Save(output, "parchment", 1024, Parchment);
        Save(output, "redleather", 512, Leather);
        Save(output, "bgdark", 512, Dark);
    }

    static void Save(Output output, string name, int size, Func<double, double, Rgb> shade) =>
        output.Bytes($"textures/{name}.jpg", $"texture{Version}", () =>
        {
            using var bmp = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Opaque);
            var px = new SKColor[size * size];
            Parallel.For(0, size, y =>
            {
                var rng = new Random(y * 7919 + size);
                for (int x = 0; x < size; x++)
                {
                    var c = shade((double)x / size, (double)y / size);
                    // Half a step of dither keeps the soft gradients from banding.
                    double d() => rng.NextDouble() - 0.5;
                    px[y * size + x] = new SKColor(B(c.R + d()), B(c.G + d()), B(c.B + d()));
                }
            });
            bmp.Pixels = px;
            using var data = bmp.Encode(SKEncodedImageFormat.Jpeg, 90);
            return data.ToArray();
        });

    static byte B(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    // Calm ivory, large soft water stains, darker foxing, paper fibres and grain.
    static Rgb Parchment(double u, double v)
    {
        var (wx, wy) = (Noise.Fbm(u, v, 3, 4, 11), Noise.Fbm(u, v, 3, 4, 12));
        double body = Noise.Fbm(u + 0.08 * wx, v + 0.08 * wy, 2, 6, 1);           // -1..1, mottling
        double stain = Noise.Fbm(u + 0.15 * wy, v + 0.15 * wx, 3, 5, 2);
        stain = Smooth(0.1, 0.8, stain) * 0.45 + Smooth(0.5, 0.62, stain) * 0.08; // soft tide line
        double fox = Smooth(0.7, 0.95, Noise.Fbm(u, v, 32, 3, 3)) * Smooth(0.0, 0.5, Noise.Fbm(u, v, 3, 2, 4));
        double fibre = Noise.Perlin(u * 12 + 0.6 * wy, v * 96 + 2.5 * wx, 12, 96, 5) * 0.6
                     + Noise.Perlin(u * 80 + 2.5 * wy, v * 10 + 0.6 * wx, 80, 10, 6) * 0.4;
        double grain = Noise.Fbm(u, v, 256, 2, 7);

        var c = Rgb.Lerp(new(0xd9, 0xc3, 0x93), new(0xef, 0xe0, 0xba), Smooth(-0.45, 0.45, body));
        c = Rgb.Lerp(c, new(0xbe, 0x9c, 0x64), stain * 0.62);
        c = Rgb.Lerp(c, new(0xa8, 0x7d, 0x48), fox * 0.18);
        return c.Add(fibre * 3 + grain * 4);
    }

    // Pebbled red leather: cells with dark creases between them, uneven dye and grain.
    static Rgb Leather(double u, double v)
    {
        var (wx, wy) = (Noise.Fbm(u, v, 4, 3, 21), Noise.Fbm(u, v, 4, 3, 22));
        var (f1, f2) = Noise.Cells(u + 0.01 * wx, v + 0.01 * wy, 64, 23);
        double crease = 1 - Smooth(0.0, 0.4, f2 - f1);
        double dome = 1 - Smooth(0.1, 0.7, f1);
        double dye = Noise.Fbm(u + 0.1 * wx, v + 0.1 * wy, 2, 5, 24);
        double wrinkle = Math.Abs(Noise.Fbm(u + 0.2 * wy, v + 0.2 * wx, 5, 3, 25));
        double grain = Noise.Fbm(u, v, 256, 2, 26);

        var c = Rgb.Lerp(new(0x4e, 0x13, 0x11), new(0x72, 0x1d, 0x19), Smooth(-0.6, 0.6, dye));
        c = Rgb.Lerp(c, new(0x80, 0x24, 0x1e), dome * 0.08);
        c = Rgb.Lerp(c, new(0x2a, 0x08, 0x07), crease * 0.14 + (1 - Smooth(0.0, 0.1, wrinkle)) * 0.1);
        return c.Add(grain * 4);
    }

    // Near-black brown with faint clouds and grain.
    static Rgb Dark(double u, double v)
    {
        var (wx, wy) = (Noise.Fbm(u, v, 3, 3, 31), Noise.Fbm(u, v, 3, 3, 32));
        double cloud = Noise.Fbm(u + 0.12 * wx, v + 0.12 * wy, 2, 6, 33);
        double grain = Noise.Fbm(u, v, 256, 2, 34);
        var c = Rgb.Lerp(new(0x07, 0x04, 0x03), new(0x2c, 0x1c, 0x11), Smooth(-0.6, 0.6, cloud));
        return c.Add(grain * 3);
    }

    static double Smooth(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    readonly record struct Rgb(double R, double G, double B)
    {
        public static Rgb Lerp(Rgb a, Rgb b, double t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
        public Rgb Add(double d) => new(R + d, G + d, B + d);
    }

    static class Noise
    {
        static uint Hash(int x, int y, int seed)
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)seed * 0xcb1ab31fu;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return h;
        }

        static int Mod(int a, int p) => ((a % p) + p) % p;

        // Gradient noise on [0, px) x [0, py) that wraps at px and py.
        public static double Perlin(double x, double y, int px, int py, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            double G(int ix, int iy, double dx, double dy)
            {
                double a = Hash(Mod(ix, px), Mod(iy, py), seed) * (Math.Tau / uint.MaxValue);
                return Math.Cos(a) * dx + Math.Sin(a) * dy;
            }
            double sx = fx * fx * fx * (fx * (fx * 6 - 15) + 10), sy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
            double a0 = G(x0, y0, fx, fy) + sx * (G(x0 + 1, y0, fx - 1, fy) - G(x0, y0, fx, fy));
            double a1 = G(x0, y0 + 1, fx, fy - 1) + sx * (G(x0 + 1, y0 + 1, fx - 1, fy - 1) - G(x0, y0 + 1, fx, fy - 1));
            return (a0 + sy * (a1 - a0)) * 1.41;
        }

        // Octaves of Perlin starting at `freq` periods per tile, roughly -1..1.
        public static double Fbm(double u, double v, int freq, int octaves, int seed)
        {
            double sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++, freq *= 2, amp *= 0.5)
            {
                sum += amp * Perlin(u * freq, v * freq, freq, freq, seed + i * 101);
                norm += amp;
            }
            return sum / norm * 1.6;
        }

        // Nearest and second nearest feature point distances in cell units, wrapping at n cells.
        public static (double F1, double F2) Cells(double u, double v, int n, int seed)
        {
            double x = u * n, y = v * n;
            int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
            double f1 = 9, f2 = 9;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                uint h = Hash(Mod(cx + i, n), Mod(cy + j, n), seed);
                double dx = cx + i + (h & 0xffff) / 65536.0 - x, dy = cy + j + (h >> 16) / 65536.0 - y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
            }
            return (f1, f2);
        }
    }
}
