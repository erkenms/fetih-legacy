using System.Globalization;
using System.Numerics;

// A player drawn as the client puts one together (Mac 1133 C3DRole, RolePart.ini), standing,
// in the first frame of its motion. Built from the client's files by path; Fetih.Web draws
// these from the copy the asset build makes (assets/players/).
//
// Body: the look, mesh % 10 (1, 2 the small and big woman 2001, 2002; 3, 4 the men 1003,
// 1004, as the c3/0001-0004 bodies show), and the armor, or the garment over it, make the armor.ini key
// look * 1000000 + type % 1000000 / 10 * 10 (no armor: look * 1000000). A dye color's texture
// is in ItemTexture.ini by that key, else the hundreds digit of the texture key. Its C3 has dummies v_armet, v_l_weapon, v_r_weapon and
// v_body, posed by the MOTI chunks of the body motion in the same order.
// Head: armet.ini look * 1000000 + helmet % 1000000 / 10 * 10 on v_armet; types 117, 118, 123,
// 141-145, 177, 178 aren't drawn, and without a drawn helmet the hair is
// look * 1000000 + 119000 + hair.
// Weapons: weapon.ini by type % 1000000 on v_r_weapon and v_l_weapon.
// Motion: 3dmotion.ini look (4 digits), stance (C3DRole::GetWeaponActionData), action 100.
sealed class PlayerLook
{
    // Facing the viewer: the equipment page's figure (Mac 1133 CDlgSubWeapon::OnOpenWindow
    // SetDir(7), drawn by ShowDummy at -45 * (direction + 1) degrees, so not turned at all)
    public const int DefaultDirection = 7;
    private const int Margin = 4;
    private const ulong Stand = 100;
    private const float Oblique = -30;

    public sealed record Gear(uint Mesh, uint Hair, uint Armor, int ArmorColor, uint Helmet, int HelmetColor,
        uint Garment, uint RightWeapon, uint LeftWeapon, int LeftColor = 0);

    // A part of an armor.ini, armet.ini or weapon.ini section, by the section's key
    private sealed record Part(ulong Key, string Mesh, string Texture);

    private readonly Func<string, byte[]?> read;
    private readonly Lazy<Dictionary<ulong, List<Part>>> armor, armet, weapon;
    private readonly Lazy<Dictionary<ulong, string>> objects, textures, motions;
    private readonly Lazy<Dictionary<ulong, Dictionary<int, string>>> dyes;

    // Each list from ini/c3.wdb first, as the client reads it, else the loose ini
    public PlayerLook(Func<string, byte[]?> read)
    {
        this.read = read;
        var wdb = new Lazy<C3Wdb?>(() => C3Wdb.Read(read("ini/c3.wdb")));
        Lazy<Dictionary<ulong, List<Part>>> Parts(string name) => new(() =>
            wdb.Value?.Parts($"ini/{name}.dbc") is { } packed
                ? packed.ToDictionary(p => p.Key, p => p.Value.Select(x => new Part(p.Key, x.Mesh, x.Texture)).ToList())
                : PartsIni(read, $"ini/{name}.ini"));
        Lazy<Dictionary<ulong, string>> Paths(string name) => new(() =>
            wdb.Value?.Table($"ini/{name}.dbc") ?? Table(read, $"ini/{name}.ini"));
        armor = Parts("armor");
        armet = Parts("armet");
        weapon = Parts("weapon");
        objects = Paths("3DObj");
        textures = Paths("3DTexture");
        motions = Paths("3dmotion");
        dyes = new(() => Dyes(read));
    }

    // Every file a look can use, for the asset build's copy
    public IEnumerable<string> Files()
    {
        yield return "ini/c3.wdb";
        yield return "ini/armor.ini";
        yield return "ini/armet.ini";
        yield return "ini/weapon.ini";
        yield return "ini/3dobj.ini";
        yield return "ini/3dtexture.ini";
        yield return "ini/3dmotion.ini";
        yield return "ini/ItemTexture.ini";
        foreach (var colors in dyes.Value.Values)
            foreach (var key in colors.Values)
                if (Texture(key) is { } dyed)
                    yield return dyed;
        foreach (var parts in armor.Value.Values.Concat(armet.Value.Values).Concat(weapon.Value.Values))
            foreach (var part in parts)
            {
                if (Mesh(part.Mesh) is { } mesh)
                    yield return mesh;
                if (Texture(part.Texture) is { } texture)
                    yield return texture;
                // The other dyes of the same part
                if (ulong.TryParse(part.Texture, out var key) && key / 100 % 10 == 3)
                    for (ulong color = 2; color <= 9; color++)
                        if (textures.Value.GetValueOrDefault(key - 300 + color * 100) is { } dyed)
                            yield return dyed;
            }
        foreach (var (key, path) in motions.Value)
            if (key / 10000000 is >= 1 and <= 4 && key % 10000 == Stand || key / 1000000 is >= 1 and <= 4 && key % 1000 == Stand)
                yield return path;
    }

    // A mesh to draw, or a dummy (v_armet, v_r_weapon...) that parts hang on, with its motion
    private sealed record Piece(C3Mesh Mesh, C3Motion? Motion, Rgba? Texture, string? On, bool Dummy);

    // The picture and the pixel the role stands on, in one frame of its standing motion
    public (Rgba Image, int X, int Y)? Draw(Gear gear, int direction = DefaultDirection, int frame = 0)
    {
        var pieces = Pieces(gear);
        return pieces.Count == 0 ? null : Pictures(pieces, direction, [frame]).FirstOrDefault();
    }

    // Every frame of the standing motion, all the same size, as the equipment page loops it
    public List<(Rgba Image, int X, int Y)> Animate(Gear gear, int direction = DefaultDirection)
    {
        var pieces = Pieces(gear);
        var frames = Math.Max(1, pieces.Where(p => p.On == null).Select(p => p.Motion?.Frames ?? 1).DefaultIfEmpty(1).Max());
        return pieces.Count == 0 ? [] : Pictures(pieces, direction, Enumerable.Range(0, frames).ToList());
    }

    private List<(Rgba Image, int X, int Y)> Pictures(List<Piece> pieces, int direction, List<int> frames)
    {
        var view = Matrix4x4.CreateRotationZ(-MathF.PI / 4 * (direction + 1)) * Matrix4x4.CreateRotationX(Oblique * MathF.PI / 180);
        var posed = frames.Select(f => Triangles(pieces, f, view)).ToList();
        var points = posed.SelectMany(t => t).SelectMany(t => new[] { t.A.Screen, t.B.Screen, t.C.Screen }).ToList();
        if (points.Count == 0)
            return [];
        int left = (int)MathF.Floor(points.Min(p => p.X)) - Margin, top = (int)MathF.Floor(points.Min(p => p.Y)) - Margin;
        int width = (int)MathF.Ceiling(points.Max(p => p.X)) + Margin - left, height = (int)MathF.Ceiling(points.Max(p => p.Y)) + Margin - top;
        if (width > 1024 || height > 1024)
            return [];
        var shift = new Vector3(-left, -top, 0);
        return posed.Select(triangles => (Raster.Draw(triangles.Select(t => t with
        {
            A = t.A with { Screen = t.A.Screen + shift },
            B = t.B with { Screen = t.B.Screen + shift },
            C = t.C with { Screen = t.C.Screen + shift },
        }).ToList(), width, height), -left, -top)).ToList();
    }

    private List<Piece> Pieces(Gear gear)
    {
        var pieces = new List<Piece>();
        var look = gear.Mesh % 10 is >= 1 and <= 4 ? gear.Mesh % 10UL : 3;
        var body = gear.Garment != 0 ? gear.Garment : gear.Armor;
        var bodyParts = armor.Value.GetValueOrDefault(look * 1000000 + body % 1000000 / 10 * 10)
            ?? armor.Value.GetValueOrDefault(look * 1000000);
        if (bodyParts == null)
            return pieces;
        var motionPath = Motion(look, Stance(gear.RightWeapon, gear.LeftWeapon), Stand) ?? Motion(look, 0, Stand);
        var motion = motionPath != null ? C3(motionPath) : null;
        foreach (var part in bodyParts)
        {
            if (C3(Mesh(part.Mesh)) is not { } file || Picture(part, gear.Garment != 0 ? 0 : gear.ArmorColor) is not { } texture)
                continue;
            for (var m = 0; m < file.Meshes.Count; m++)
            {
                var mesh = file.Meshes[m];
                var dummy = mesh.Name.StartsWith("v_", StringComparison.OrdinalIgnoreCase) && !mesh.Name.Equals("v_body", StringComparison.OrdinalIgnoreCase);
                pieces.Add(new Piece(mesh, motion?.Motions.ElementAtOrDefault(m) ?? file.Motions.ElementAtOrDefault(m), texture, null, dummy));
            }
        }

        var head = gear.Helmet % 1000000 / 1000 is 117 or 118 or 123 or (>= 141 and <= 145) or 177 or 178 ? 0 : gear.Helmet;
        var headParts = head != 0 ? armet.Value.GetValueOrDefault(look * 1000000 + head % 1000000 / 10 * 10) : null;
        var headColor = gear.HelmetColor;
        if (headParts == null && gear.Hair != 0)
        {
            headParts = armet.Value.GetValueOrDefault(look * 1000000 + 119000 + gear.Hair % 1000);
            headColor = 0;
        }
        Attach(pieces, headParts, headColor, "v_armet");
        if (gear.RightWeapon != 0)
            Attach(pieces, weapon.Value.GetValueOrDefault(gear.RightWeapon % 1000000), 0, "v_r_weapon");
        if (gear.LeftWeapon != 0)
            Attach(pieces, weapon.Value.GetValueOrDefault(gear.LeftWeapon % 1000000), gear.LeftColor, "v_l_weapon");
        return pieces;
    }

    private void Attach(List<Piece> pieces, List<Part>? parts, int color, string dummy)
    {
        foreach (var part in parts ?? [])
        {
            if (C3(Mesh(part.Mesh)) is not { } file || Picture(part, color) is not { } texture)
                continue;
            for (var m = 0; m < file.Meshes.Count; m++)
                pieces.Add(new Piece(file.Meshes[m], file.Motions.ElementAtOrDefault(m) ?? file.Motions.FirstOrDefault(), texture, dummy, false));
        }
    }

    // A part's motion runs on the same frame number as the body's, wrapped to its length
    private static Matrix4x4[]? PoseAt(C3Motion? motion, int frame) =>
        motion?.PoseAt(motion.Frames > 0 ? frame % motion.Frames : 0);

    private static List<Raster.Triangle> Triangles(List<Piece> pieces, int frame, Matrix4x4 view)
    {
        var dummies = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        foreach (var piece in pieces.Where(p => p.Dummy))
            dummies.TryAdd(piece.Mesh.Name, piece.Mesh.Initial * Bone(PoseAt(piece.Motion, frame), 0));
        var triangles = new List<Raster.Triangle>();
        foreach (var piece in pieces.Where(p => !p.Dummy && p.Texture != null))
            Add(triangles, piece.Mesh, PoseAt(piece.Motion, frame),
                piece.On != null ? dummies.GetValueOrDefault(piece.On, Matrix4x4.Identity) : Matrix4x4.Identity, piece.Texture!, view);
        return triangles;
    }

    // c3.wdb keys a motion look * 10^7 + stance * 10^4 + action, 3dmotion.ini look * 10^6 +
    // stance * 1000 + action
    private string? Motion(ulong look, ulong stance, ulong action) =>
        motions.Value.GetValueOrDefault(look * 10000000 + stance * 10000 + action)
        ?? motions.Value.GetValueOrDefault(look * 1000000 + stance * 1000 + action);

    // The 3-digit stance of the body motion: 000 bare hands, the weapon's type, 6xx two
    // one-handed weapons, 7xx a weapon and a shield (C3DRole::GetWeaponActionData)
    public static ulong Stance(uint right, uint left)
    {
        ulong r = right % 1000000, l = left % 1000000;
        if (r != 0 && l == 0)
            return r / 1000 is 611 ? 675 : r / 1000;
        if (r == 0)
            return l != 0 ? 700UL : 0UL;
        if (r / 1000 == 601 || l / 1000 == 601)
            return 672;
        if (r / 1000 == 610 || l / 1000 == 610)
            return 673;
        if (r / 1000 == 611 || l / 1000 == 612)
            return 674;
        if (l / 100000 == 9 || l / 1000 == 380)
            return 700 + r / 10000;
        if (l / 100000 == 4 || l / 1000 == 360)
            return 600 + r % 100000 / 10000 * 10 + l % 100000 / 10000;
        if (r / 1000 == 500)
            return 500;
        return r / 1000 == 370 ? 370UL : 0UL;
    }

    private static void Add(List<Raster.Triangle> triangles, C3Mesh mesh, Matrix4x4[]? pose, Matrix4x4 parent, Rgba texture, Matrix4x4 view)
    {
        var screen = new Vector3[mesh.Vertices.Length];
        for (var i = 0; i < screen.Length; i++)
        {
            var v = mesh.Vertices[i];
            var skinned = Vector3.Transform(v.Position, mesh.Initial * Bone(pose, v.Bone0)) * v.Weight0;
            if (v.Weight1 > 0)
                skinned += Vector3.Transform(v.Position, mesh.Initial * Bone(pose, v.Bone1)) * v.Weight1;
            var p = Vector3.Transform(Vector3.Transform(skinned, parent), view);
            screen[i] = new Vector3(p.X, p.Z, -p.Y);
        }
        for (var t = 0; t < mesh.Triangles.Length / 3; t++)
        {
            int a = mesh.Triangles[t * 3], b = mesh.Triangles[t * 3 + 1], c = mesh.Triangles[t * 3 + 2];
            triangles.Add(new Raster.Triangle(
                new(screen[a], mesh.Vertices[a].Uv), new(screen[b], mesh.Vertices[b].Uv), new(screen[c], mesh.Vertices[c].Uv),
                texture, Alpha: t >= mesh.NormalTriangles));
        }
    }

    private static Matrix4x4 Bone(Matrix4x4[]? pose, int bone) =>
        pose != null && bone >= 0 && bone < pose.Length ? pose[bone] : Matrix4x4.Identity;

    private string? Mesh(string key) => ulong.TryParse(key, out var k) ? objects.Value.GetValueOrDefault(k) : null;
    private string? Texture(string key) => ulong.TryParse(key, out var k) ? textures.Value.GetValueOrDefault(k) : null;

    // The part's texture in a dye color (2-9), else as the ini names it
    private Rgba? Picture(Part part, int color)
    {
        if (!ulong.TryParse(part.Texture, out var k))
            return null;
        var path = color is < 2 or > 9 ? null
            : dyes.Value.GetValueOrDefault(part.Key)?.GetValueOrDefault(color) is { } listed ? Texture(listed)
            : textures.Value.GetValueOrDefault(k / 1000 * 1000 + (ulong)color * 100 + k % 100);
        path ??= textures.Value.GetValueOrDefault(k);
        if (path == null || read(path) is not { } data)
            return null;
        try
        {
            return Images.Decode(data);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private C3File? C3(string? path)
    {
        if (path == null || read(path) is not { } data || !C3File.IsC3(data))
            return null;
        try
        {
            return C3File.Read(data);
        }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            return null;
        }
    }

    // "key=value" lines with numeric keys
    private static Dictionary<ulong, string> Table(Func<string, byte[]?> read, string path)
    {
        var table = new Dictionary<ulong, string>();
        foreach (var raw in ClientFiles.Gbk.GetString(read(path) ?? []).Split('\n'))
        {
            var eq = raw.IndexOf('=');
            if (eq > 0 && ulong.TryParse(raw.AsSpan(0, eq).Trim(), CultureInfo.InvariantCulture, out var key))
                table.TryAdd(key, raw[(eq + 1)..].Trim().Replace('\\', '/'));
        }
        return table;
    }

    // [key] sections with Part, Mesh<n> and Texture<n> (3dobj.ini and 3dtexture.ini keys)
    private static Dictionary<ulong, List<Part>> PartsIni(Func<string, byte[]?> read, string path)
    {
        var parts = new Dictionary<ulong, List<Part>>();
        foreach (var (key, values) in Sections(read, path))
        {
            var count = int.TryParse(values.GetValueOrDefault("Part"), out var n) ? n : 1;
            var list = new List<Part>();
            for (var i = 0; i < count; i++)
                if (values.GetValueOrDefault($"Mesh{i}") is { } mesh && values.GetValueOrDefault($"Texture{i}") is { } texture)
                    list.Add(new Part(key, mesh, texture));
            parts.TryAdd(key, list);
        }
        return parts;
    }

    // ItemTexture.ini: per part key, Amount pairs of Color<n> and Texture<n> (a 3dtexture.ini key)
    private static Dictionary<ulong, Dictionary<int, string>> Dyes(Func<string, byte[]?> read)
    {
        var dyes = new Dictionary<ulong, Dictionary<int, string>>();
        foreach (var (key, values) in Sections(read, "ini/ItemTexture.ini"))
        {
            var colors = new Dictionary<int, string>();
            var amount = int.TryParse(values.GetValueOrDefault("Amount"), out var n) ? n : 0;
            for (var i = 0; i < amount; i++)
                if (int.TryParse(values.GetValueOrDefault($"Color{i}"), out var color) && values.GetValueOrDefault($"Texture{i}") is { } texture)
                    colors.TryAdd(color, texture);
            dyes.TryAdd(key, colors);
        }
        return dyes;
    }

    // [number] sections of an ini file, in order
    private static List<(ulong Key, Dictionary<string, string> Values)> Sections(Func<string, byte[]?> read, string path)
    {
        Dictionary<string, string>? section = null;
        var sections = new List<(ulong Key, Dictionary<string, string> Values)>();
        foreach (var raw in ClientFiles.Gbk.GetString(read(path) ?? []).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = null;
                if (ulong.TryParse(line[1..^1], CultureInfo.InvariantCulture, out var key))
                    sections.Add((key, section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));
                continue;
            }
            var eq = line.IndexOf('=');
            if (section != null && eq > 0)
                section.TryAdd(line[..eq].Trim(), line[(eq + 1)..].Trim());
        }
        return sections;
    }
}
