using System.Text;

// client/text/: the client's Turkish text, UTF-8. ini/X.ini holds the [Section] and key=value
// lines of the client's ini/X.ini that are text; ini/X.dat.ini the item (itemtype.dat: [ID]
// Name, Kind, Desc) or skill (magictype.dat: [type] Name) names; monster.dat's [English] Name renames
// that section, which the client finds by the name the server sends (monsters.json). " ;; note" ends a line's value and
// isn't written ("Claude": not reviewed yet); a line noted "EN" isn't translated yet and the
// client keeps its own. Where the client's value uses '~' for spaces,
// spaces become '~' again, past the tokens it keeps apart with spaces (shops: "ID flag text").
static class ClientTexts {
    static readonly Encoding Turkish = Fetih.Network.Packets.ClientText.Encoding;
    static readonly Encoding Strict = Encoding.GetEncoding(1254, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

    public static Dictionary<string, byte[]> Build(string textDir, IReadOnlyDictionary<string, string> files) {
        var built = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(textDir))
            return built;
        foreach (var path in Directory.EnumerateFiles(textDir, "*.ini", SearchOption.AllDirectories)) {
            var rel = Path.GetRelativePath(textDir, path).Replace('\\', '/');
            var target = rel.EndsWith(".dat.ini", StringComparison.OrdinalIgnoreCase) ? rel[..^4] : rel;
            if (!files.TryGetValue(target, out var source))
                throw new InvalidDataException($"client/text/{rel}: no {target} in the client");
            var texts = Read(path, rel);
            built[target] = Path.GetFileName(target).ToLowerInvariant() switch {
                "itemtype.dat" => Dat(File.ReadAllBytes(source), texts, rel, 0, new() { ["Name"] = 1, ["Kind"] = 53, ["Desc"] = 54 }),
                "magictype.dat" => Dat(File.ReadAllBytes(source), texts, rel, 1, new() { ["Name"] = 3 }),
                "monster.dat" => Sections(File.ReadAllBytes(source), texts, rel),
                "userhelpinfo.dat" or "mapdestination.dat" or "mounttype.dat" =>
                    ClientBuild.TqCipher.Encrypt(Ini(ClientBuild.TqCipher.Decrypt(File.ReadAllBytes(source)), texts, rel)),
                "achievement.dat" => Achievements(File.ReadAllBytes(source), texts, rel),
                "tips.dat" => Tips(File.ReadAllBytes(source), texts, rel),
                "showhandrule.ini" => Lines(File.ReadAllBytes(source), texts, rel),
                var name when Tables.TryGetValue(name, out var table) => Fields(File.ReadAllBytes(source), texts, rel, table),
                _ when target.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) => Ini(File.ReadAllBytes(source), texts, rel),
                _ => throw new InvalidDataException($"client/text/{rel}: can't write {target}"),
            };
        }
        return built;
    }

    sealed record Text(string Value, int Line) { public bool Used; }

    // Files of one entry a line, fields split by Separator: [the first Keys fields] Name=field.
    // Rest: the last field runs to the end of the line. Section: only lines in that [section].
    // Keep in step with Studio's ClientTextStore.Tables.
    sealed record Table(char Separator, int Keys, Dictionary<string, int> Columns, bool Rest = false, string? Section = null);

    static readonly Dictionary<string, Table> Tables = new() {
        ["professionalname.ini"] = new(',', 1, new() { ["Name"] = 1, ["Female"] = 2 }),
        ["weaponskillname.ini"] = new(',', 1, new() { ["Name"] = 1 }),
        ["eventtypename.ini"] = new(',', 2, new() { ["Name"] = 2 }),
        ["emotionico.ini"] = new(' ', 1, new() { ["Name"] = 1 }),
        ["classdesc.ini"] = new(' ', 1, new() { ["Name"] = 1 }, Rest: true),
        ["viptrans.ini"] = new(' ', 2, new() { ["Name"] = 2 }),
        ["synmembertitle.ini"] = new(' ', 1, new() { ["Name"] = 1 }, Rest: true),
        ["region.ini"] = new(' ', 6, new() { ["Name"] = 6, ["Name2"] = 7 }),
        ["racepointshop.ini"] = new(' ', 1, new() { ["Desc"] = 1 }, Rest: true, Section: "recommend"),
    };

    static Dictionary<(string Section, string Key), Text> Read(string path, string rel) {
        var texts = new Dictionary<(string, string), Text>();
        var section = "";
        var number = 0;
        foreach (var raw in File.ReadLines(path, Encoding.UTF8)) {
            number++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']')) {
                section = line[1..^1];
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0)
                throw new InvalidDataException($"client/text/{rel}:{number}: not key=value");
            var value = line[(eq + 1)..];
            var note = value.IndexOf(" ;;", StringComparison.Ordinal);
            if (note >= 0) {
                if (value[(note + 3)..].Trim() == "EN")
                    continue;
                value = value[..note];
            }
            try {
                Strict.GetBytes(value);
            } catch (EncoderFallbackException e) {
                throw new InvalidDataException($"client/text/{rel}:{number}: '{e.CharUnknown}' isn't in Windows-1254");
            }
            if (!texts.TryAdd((section, line[..eq].Trim()), new Text(value.TrimEnd(), number)))
                throw new InvalidDataException($"client/text/{rel}:{number}: {line[..eq]} twice");
        }
        return texts;
    }

    static string Tildes(string original, string value) {
        if (!original.Contains('~'))
            return value;
        var keep = original.Count(c => c == ' ');
        var parts = value.Split(' ', keep + 1);
        if (parts.Length <= keep)
            return value;
        parts[keep] = parts[keep].Replace(' ', '~');
        return string.Join(' ', parts);
    }

    static void Unused(Dictionary<(string Section, string Key), Text> texts, string rel) {
        foreach (var ((section, key), text) in texts)
            if (!text.Used)
                throw new InvalidDataException($"client/text/{rel}:{text.Line}: [{section}] {key} isn't in the client");
    }

    // Lines are kept byte for byte but the values given; Latin1 maps each byte to one char
    static byte[] Ini(byte[] original, Dictionary<(string, string), Text> texts, string rel) {
        var output = new MemoryStream();
        var section = "";
        var start = 0;
        while (start < original.Length) {
            var end = Array.IndexOf(original, (byte)'\n', start);
            end = end < 0 ? original.Length : end + 1;
            var line = Encoding.Latin1.GetString(original, start, end - start);
            var trimmed = line.Trim();
            var eq = line.IndexOf('=');
            if (trimmed.StartsWith('[') && trimmed.Contains(']'))
                section = trimmed[1..trimmed.IndexOf(']')];
            else if (eq > 0 && !trimmed.StartsWith(';') && !trimmed.StartsWith("//")
                     && texts.TryGetValue((section, line[..eq].Trim()), out var text)) {
                text.Used = true;
                var value = line[(eq + 1)..].TrimEnd('\r', '\n');
                var lead = value.Length - value.TrimStart().Length;
                output.Write(original, start, eq + 1 + lead);
                output.Write(Turkish.GetBytes(Tildes(value.Trim(), text.Value)));
                output.Write(Encoding.Latin1.GetBytes(line[(line.TrimEnd('\r', '\n').Length)..]));
                start = end;
                continue;
            }
            output.Write(original, start, end - start);
            start = end;
        }
        Unused(texts, rel);
        return output.ToArray();
    }

    static byte[] Fields(byte[] original, Dictionary<(string, string), Text> texts, string rel, Table table) {
        var output = new MemoryStream();
        var section = "";
        var start = 0;
        while (start < original.Length) {
            var end = Array.IndexOf(original, (byte)'\n', start);
            end = end < 0 ? original.Length : end + 1;
            var line = Encoding.Latin1.GetString(original, start, end - start);
            var body = line.TrimEnd('\r', '\n');
            var trimmed = body.Trim();
            if (trimmed.StartsWith('[') && trimmed.Contains(']'))
                section = trimmed[1..trimmed.IndexOf(']')];
            else if (trimmed.Length > 0 && !trimmed.StartsWith("//") && !trimmed.Contains('=')
                     && (table.Section == null || section.Equals(table.Section, StringComparison.OrdinalIgnoreCase))) {
                var fields = table.Rest ? body.Split(table.Separator, table.Columns.Values.Max() + 1) : body.Split(table.Separator);
                if (fields.Length > table.Keys) {
                    var key = string.Join(table.Separator, fields[..table.Keys]);
                    foreach (var (name, column) in table.Columns)
                        if (column < fields.Length && texts.TryGetValue((key, name), out var text)) {
                            text.Used = true;
                            fields[column] = Encoding.Latin1.GetString(Turkish.GetBytes(Field(fields[column], text, rel, table)));
                        }
                    line = string.Join(table.Separator, fields) + line[body.Length..];
                }
            }
            output.Write(Encoding.Latin1.GetBytes(line));
            start = end;
        }
        Unused(texts, rel);
        return output.ToArray();
    }

    static string Field(string original, Text text, string rel, Table table) {
        var value = original.Contains('~') ? text.Value.Replace(' ', '~') : text.Value;
        if (value.Contains(table.Separator) && !(table.Rest && table.Separator == ' '))
            throw new InvalidDataException($"client/text/{rel}:{text.Line}: no '{table.Separator}' in this field");
        return value;
    }

    // ShowHandRule.ini: plain text; key n is line n
    static byte[] Lines(byte[] original, Dictionary<(string, string), Text> texts, string rel) {
        var lines = Encoding.Latin1.GetString(original).Split('\n');
        for (var i = 0; i < lines.Length; i++)
            if (texts.TryGetValue(("", (i + 1).ToString()), out var text)) {
                text.Used = true;
                var body = lines[i].TrimEnd('\r');
                lines[i] = Encoding.Latin1.GetString(Turkish.GetBytes(text.Value)) + lines[i][body.Length..];
            }
        Unused(texts, rel);
        return Encoding.Latin1.GetBytes(string.Join('\n', lines));
    }

    // Achievement.dat: TQ-ciphered lines "ID type name description points icon null", '~' for spaces
    static byte[] Achievements(byte[] encrypted, Dictionary<(string, string), Text> texts, string rel) {
        var lines = Encoding.Latin1.GetString(ClientBuild.TqCipher.Decrypt(encrypted)).Split("\r\n");
        for (var i = 0; i < lines.Length; i++) {
            var fields = lines[i].Split(' ');
            if (fields.Length != 7)
                continue;
            foreach (var (name, column) in new[] { ("Name", 2), ("Desc", 3) })
                if (texts.TryGetValue((fields[0], name), out var text)) {
                    text.Used = true;
                    fields[column] = Encoding.Latin1.GetString(Turkish.GetBytes(text.Value.Replace(' ', '~')));
                }
            lines[i] = string.Join(' ', fields);
        }
        Unused(texts, rel);
        return ClientBuild.TqCipher.Encrypt(Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
    }

    // Tips.dat: 32-byte name, u32, u32 group count; per group u32 count, then per tip u32 length
    // and that many bytes, NUL-terminated. [group] Tip<n>.
    static byte[] Tips(byte[] original, Dictionary<(string, string), Text> texts, string rel) {
        var output = new MemoryStream();
        output.Write(original, 0, 40);
        var at = 40;
        var groups = BitConverter.ToInt32(original, 36);
        for (var g = 0; g < groups; g++) {
            var count = BitConverter.ToInt32(original, at);
            output.Write(original, at, 4);
            at += 4;
            for (var i = 0; i < count; i++) {
                var length = BitConverter.ToInt32(original, at);
                var tip = original[(at + 4)..(at + 4 + length)];
                at += 4 + length;
                if (texts.TryGetValue((g.ToString(), $"Tip{i}"), out var text)) {
                    text.Used = true;
                    tip = [.. Turkish.GetBytes(text.Value), 0];
                }
                output.Write(BitConverter.GetBytes(tip.Length));
                output.Write(tip);
            }
        }
        output.Write(original, at, original.Length - at);
        Unused(texts, rel);
        return output.ToArray();
    }

    // monster.dat: TQ-ciphered ini; each [section] is a monster name
    static byte[] Sections(byte[] encrypted, Dictionary<(string, string), Text> texts, string rel) {
        var lines = Encoding.Latin1.GetString(ClientBuild.TqCipher.Decrypt(encrypted)).Split('\n');
        for (var i = 0; i < lines.Length; i++) {
            var line = lines[i].TrimEnd('\r');
            if (line.StartsWith('[') && line.EndsWith(']') && texts.TryGetValue((line[1..^1], "Name"), out var text)) {
                text.Used = true;
                lines[i] = $"[{Encoding.Latin1.GetString(Turkish.GetBytes(text.Value))}]" + lines[i][line.Length..];
            }
        }
        Unused(texts, rel);
        return ClientBuild.TqCipher.Encrypt(Encoding.Latin1.GetBytes(string.Join('\n', lines)));
    }

    // itemtype.dat and magictype.dat: TQ-ciphered lines of @@-separated fields
    static byte[] Dat(byte[] encrypted, Dictionary<(string, string), Text> texts, string rel, int idField, Dictionary<string, int> columns) {
        var lines = Encoding.Latin1.GetString(ClientBuild.TqCipher.Decrypt(encrypted)).Split("\r\n");
        for (var i = 0; i < lines.Length; i++) {
            var fields = lines[i].Split("@@");
            if (fields.Length <= idField)
                continue;
            foreach (var (name, column) in columns)
                if (fields.Length > column && texts.TryGetValue((fields[idField], name), out var text)) {
                    text.Used = true;
                    fields[column] = Encoding.Latin1.GetString(Turkish.GetBytes(text.Value.Replace(' ', '~')));
                }
            lines[i] = string.Join("@@", fields);
        }
        Unused(texts, rel);
        return ClientBuild.TqCipher.Encrypt(Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
    }
}
