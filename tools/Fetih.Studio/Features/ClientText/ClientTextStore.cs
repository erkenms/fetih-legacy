namespace Fetih.Web.Features.ClientText;

using System.Security.Cryptography;
using System.Text;
using Fetih.Game.Items;

// client/text/ (the client's Turkish, see tools/build/ClientTexts.cs) next to the English of
// the 5619 client it's written into. Notes after " ;;" mark lines: "Claude" not reviewed
// yet, "EN" not translated.
public sealed class ClientTextStore(WebConfiguration config)
{
    public const string Claude = "Claude", English = "EN";

    private static readonly Encoding Gbk = CreateGbk();
    private static readonly Encoding Turkish = Encoding.GetEncoding(1254, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly Dictionary<string, Dictionary<(string, string), string>> originals = new();

    public sealed record Line(int Index, string Section, string Key, string Value, string? Note);

    public sealed record TextFile(string Name, string Hash, IReadOnlyList<Line> Lines)
    {
        public int Count(string note) => this.Lines.Count(l => l.Note == note);
    }

    public sealed record Edit(string Section, string Key, string Value, bool Reviewed);

    public string TextDirectory =>
        Path.GetFullPath(Path.Combine(WebConfiguration.PathsSection.Resolve(config.Paths.DataDirectory)
            ?? throw new InvalidOperationException("Paths.DataDirectory isn't set"), "..", "client", "text"));

    public IReadOnlyList<string> Files() =>
        Directory.Exists(this.TextDirectory)
            ? Directory.EnumerateFiles(this.TextDirectory, "*.ini", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(this.TextDirectory, p).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase).ToList()
            : [];

    public TextFile Read(string name)
    {
        var path = this.PathOf(name);
        var bytes = File.ReadAllBytes(path);
        var lines = new List<Line>();
        var section = "";
        var raw = Encoding.UTF8.GetString(bytes).Split('\n');
        for (int i = 0; i < raw.Length; i++)
        {
            var line = raw[i].TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                section = trimmed[1..^1];
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0 || trimmed.StartsWith(';'))
                continue;
            var value = line[(eq + 1)..];
            string? note = null;
            int at = value.IndexOf(" ;;", StringComparison.Ordinal);
            if (at >= 0)
            {
                note = value[(at + 3)..].Trim();
                value = value[..at];
            }
            lines.Add(new Line(i, section, line[..eq].Trim(), value.TrimEnd(), note));
        }
        return new TextFile(name, Convert.ToHexString(SHA256.HashData(bytes)), lines);
    }

    // The 5619 client's text for each key, with spaces for '~'
    public IReadOnlyDictionary<(string Section, string Key), string> Originals(string name)
    {
        lock (this.originals)
        {
            if (this.originals.TryGetValue(name, out var cached))
                return cached;
            var result = new Dictionary<(string, string), string>();
            var client = WebConfiguration.PathsSection.Resolve(config.Paths.BaseClientDirectory);
            var target = name.EndsWith(".dat.ini", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
            var path = client == null ? null : Find(client, target);
            if (path != null)
            {
                var bytes = File.ReadAllBytes(path);
                switch (Path.GetFileName(target).ToLowerInvariant())
                {
                    case "itemtype.dat":
                        Dat(bytes, result, 0, ("Name", 1), ("Kind", 53), ("Desc", 54));
                        break;
                    case "magictype.dat":
                        Dat(bytes, result, 1, ("Name", 3));
                        break;
                    case "monster.dat":
                        TqFileCipher.Decrypt(bytes);
                        foreach (var line in Gbk.GetString(bytes).Split('\n').Select(l => l.Trim()))
                            if (line.StartsWith('[') && line.EndsWith(']'))
                                result.TryAdd((line[1..^1], "Name"), line[1..^1]);
                        break;
                    case "userhelpinfo.dat":
                    case "mapdestination.dat":
                    case "mounttype.dat":
                        TqFileCipher.Decrypt(bytes);
                        Ini(Gbk.GetString(bytes), result);
                        break;
                    case "achievement.dat":
                        TqFileCipher.Decrypt(bytes);
                        foreach (var fields in Gbk.GetString(bytes).Split("\r\n").Select(l => l.Split(' ')).Where(f => f.Length == 7))
                        {
                            result.TryAdd((fields[0], "Name"), fields[2].Replace('~', ' '));
                            result.TryAdd((fields[0], "Desc"), fields[3].Replace('~', ' '));
                        }
                        break;
                    case "tips.dat":
                        Tips(bytes, result);
                        break;
                    case "showhandrule.ini":
                        var lines = Gbk.GetString(bytes).Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                            if (lines[i].Trim().Length > 0)
                                result.TryAdd(("", (i + 1).ToString()), lines[i].TrimEnd('\r'));
                        break;
                    case var file when Tables.TryGetValue(file, out var table):
                        Fields(Gbk.GetString(bytes), result, table);
                        break;
                    default:
                        Ini(Gbk.GetString(bytes), result);
                        break;
                }
            }
            this.originals[name] = result;
            return result;
        }
    }

    // As tools/build/ClientTexts.cs reads the files of one entry a line: [the first Keys fields]
    // Name=field, the last field to the end of the line when Rest, only in Section if given
    private sealed record Table(char Separator, int Keys, (string Name, int Column)[] Columns, bool Rest = false, string? Section = null);

    private static readonly Dictionary<string, Table> Tables = new()
    {
        ["professionalname.ini"] = new(',', 1, [("Name", 1), ("Female", 2)]),
        ["weaponskillname.ini"] = new(',', 1, [("Name", 1)]),
        ["eventtypename.ini"] = new(',', 2, [("Name", 2)]),
        ["emotionico.ini"] = new(' ', 1, [("Name", 1)]),
        ["classdesc.ini"] = new(' ', 1, [("Name", 1)], Rest: true),
        ["viptrans.ini"] = new(' ', 2, [("Name", 2)]),
        ["synmembertitle.ini"] = new(' ', 1, [("Name", 1)], Rest: true),
        ["region.ini"] = new(' ', 6, [("Name", 6), ("Name2", 7)]),
        ["racepointshop.ini"] = new(' ', 1, [("Desc", 1)], Rest: true, Section: "recommend"),
    };

    private static void Fields(string text, Dictionary<(string, string), string> result, Table table)
    {
        var section = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.Contains(']'))
            {
                section = trimmed[1..trimmed.IndexOf(']')];
                continue;
            }
            if (trimmed.Length == 0 || trimmed.StartsWith("//") || trimmed.Contains('=')
                || (table.Section != null && !section.Equals(table.Section, StringComparison.OrdinalIgnoreCase)))
                continue;
            var fields = table.Rest ? line.Split(table.Separator, table.Columns.Max(c => c.Column) + 1) : line.Split(table.Separator);
            if (fields.Length <= table.Keys)
                continue;
            var key = string.Join(table.Separator, fields[..table.Keys]);
            foreach (var (name, column) in table.Columns)
                if (column < fields.Length)
                    result.TryAdd((key, name), fields[column].Replace('~', ' '));
        }
    }

    // Edited lines lose their note: what's there now is ours
    public async Task<string?> SaveAsync(string name, string expectedHash, IReadOnlyList<Edit> edits, CancellationToken ct)
    {
        await this.writeGate.WaitAsync(ct);
        try
        {
            var file = this.Read(name);
            if (file.Hash != expectedHash)
                return "Dosya bu arada değişmiş. Sayfayı yenileyip tekrar dene.";
            var byKey = file.Lines.ToDictionary(l => (l.Section, l.Key));
            var path = this.PathOf(name);
            var raw = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(path, ct)).Split('\n');
            foreach (var edit in edits)
            {
                if (!byKey.TryGetValue((edit.Section, edit.Key), out var line))
                    return $"[{edit.Section}] {edit.Key} dosyada yok.";
                var value = edit.Value.ReplaceLineEndings(" ").Trim();
                if (value.Contains(" ;;", StringComparison.Ordinal))
                    return $"{edit.Key}: \" ;;\" not için ayrılmış.";
                try
                {
                    Turkish.GetBytes(value);
                }
                catch (EncoderFallbackException e)
                {
                    return $"{edit.Key}: '{e.CharUnknown}' istemcinin kod sayfasında (1254) yok.";
                }
                var note = value != line.Value || edit.Reviewed ? null : line.Note;
                raw[line.Index] = $"{line.Key}={value}{(note == null ? "" : " ;; " + note)}";
            }
            await File.WriteAllTextAsync(path, string.Join('\n', raw), new UTF8Encoding(false), ct);
            return null;
        }
        finally
        {
            this.writeGate.Release();
        }
    }

    private string PathOf(string name)
    {
        var path = Path.GetFullPath(Path.Combine(this.TextDirectory, name));
        if (!path.StartsWith(this.TextDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            throw new FileNotFoundException($"No client/text/{name}");
        return path;
    }

    private static string? Find(string root, string relative)
    {
        var path = root;
        foreach (var part in relative.Split('/'))
        {
            var match = Directory.Exists(path)
                ? Directory.EnumerateFileSystemEntries(path).FirstOrDefault(p => string.Equals(Path.GetFileName(p), part, StringComparison.OrdinalIgnoreCase))
                : null;
            if (match == null)
                return null;
            path = match;
        }
        return File.Exists(path) ? path : null;
    }

    private static void Ini(string text, Dictionary<(string, string), string> result)
    {
        var section = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith("//"))
                continue;
            if (line.StartsWith('[') && line.Contains(']'))
            {
                section = line[1..line.IndexOf(']')];
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0)
                result.TryAdd((section, line[..eq].Trim()), Spaces(line[(eq + 1)..].Trim()));
        }
    }

    // Tips.dat as tools/build/ClientTexts.cs reads it: [group] Tip<n>
    private static void Tips(byte[] data, Dictionary<(string, string), string> result)
    {
        int at = 40, groups = BitConverter.ToInt32(data, 36);
        for (int g = 0; g < groups; g++)
        {
            int count = BitConverter.ToInt32(data, at);
            at += 4;
            for (int i = 0; i < count; i++)
            {
                int length = BitConverter.ToInt32(data, at);
                result.TryAdd((g.ToString(), $"Tip{i}"), Gbk.GetString(data, at + 4, length).TrimEnd('\0'));
                at += 4 + length;
            }
        }
    }

    private static void Dat(byte[] data, Dictionary<(string, string), string> result, int idField, params (string Name, int Column)[] columns)
    {
        TqFileCipher.Decrypt(data);
        foreach (var line in Gbk.GetString(data).Split("\r\n"))
        {
            var fields = line.Split("@@");
            if (fields.Length <= idField)
                continue;
            foreach (var (label, column) in columns)
                if (fields.Length > column)
                    result.TryAdd((fields[idField], label), fields[column].Replace('~', ' '));
        }
    }

    // As client/text writes it: '~' is a space past the tokens the value keeps apart with spaces
    private static string Spaces(string value)
    {
        if (!value.Contains('~'))
            return value;
        int keep = value.Count(c => c == ' ');
        var parts = value.Split(' ', keep + 1);
        parts[^1] = parts[^1].Replace('~', ' ');
        return string.Join(' ', parts);
    }

    private static Encoding CreateGbk()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(936);
    }
}
