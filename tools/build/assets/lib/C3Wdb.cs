using System.Buffers.Binary;
using System.Text;

// ini/c3.wdb: the client's binary copies of its role ini files, read before the loose ini/
// (Mac 1133 CGameDBPack). "BDMG", total size, directory offset, entry count; the directory is
// count 84-byte entries, MPQ-encrypted with key 0xEFFEAABB:
//   uint32 name hash, offset, size, size, 0, char name[64]   ("ini/armor.dbc")
// The hash is the MPQ string hash (seeds 0x7FED7FED, 0xEEEEEEEE) of the upper-cased name.
// Blocks:
//   MESH  count, then per record uint32 key, part count, per part uint32 mesh, texture,
//         mix texture, and bytes mix option, ASB, ADB, material         (armor.ini and kin)
//   RSDB  count, then count (key, offset) pairs and NUL-ended strings at block + offset; keys
//         are uint32, or uint64 when the pairs are 12 bytes (3dmotion, weaponmotion)
sealed class C3Wdb
{
    private static readonly uint[] Crypt = CryptTable();
    private readonly byte[] data;
    private readonly Dictionary<uint, (int Offset, int Size)> entries = new();

    private C3Wdb(byte[] data) => this.data = data;

    public static C3Wdb? Read(byte[]? data)
    {
        if (data == null || data.Length < 16 || !data.AsSpan(0, 4).SequenceEqual("BDMG"u8))
            return null;
        var wdb = new C3Wdb(data);
        int directory = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)), count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        for (var i = 0; i < count; i++)
        {
            var at = directory + i * 84;
            if (at < 0 || at + 84 > data.Length)
                break;
            var entry = Decrypt(data.AsSpan(at, 84), 0xEFFEAABB);
            int offset = (int)entry[1], size = (int)entry[2];
            if (offset >= 0 && size >= 0 && offset + size <= data.Length)
                wdb.entries.TryAdd(entry[0], (offset, size));
        }
        return wdb;
    }

    // armor.ini-like part lists: key -> (mesh, texture) per part
    public Dictionary<ulong, List<(string Mesh, string Texture)>>? Parts(string name)
    {
        var block = Block(name, "MESH");
        if (block.IsEmpty)
            return null;
        var parts = new Dictionary<ulong, List<(string, string)>>();
        var count = U32(block, 4);
        var at = 8;
        for (var i = 0; i < count && at + 8 <= block.Length; i++)
        {
            uint key = U32(block, at), amount = U32(block, at + 4);
            at += 8;
            var list = new List<(string, string)>();
            for (var p = 0; p < amount && at + 16 <= block.Length; p++, at += 16)
                list.Add((U32(block, at).ToString(), U32(block, at + 4).ToString()));
            parts.TryAdd(key, list);
        }
        return parts;
    }

    // 3dobj.ini-like key=path tables
    public Dictionary<ulong, string>? Table(string name)
    {
        var block = Block(name, "RSDB");
        if (block.IsEmpty)
            return null;
        var table = new Dictionary<ulong, string>();
        var count = (int)U32(block, 4);
        if (count == 0)
            return table;
        var wide = 8L + count * 12 <= block.Length && U32(block, 16) == 8 + count * 12;
        var size = wide ? 12 : 8;
        for (var i = 0; i < count; i++)
        {
            var at = 8 + i * size;
            if (at + size > block.Length)
                break;
            var key = wide ? BinaryPrimitives.ReadUInt64LittleEndian(block[at..]) : U32(block, at);
            var offset = (int)U32(block, at + size - 4);
            if (offset < 0 || offset >= block.Length)
                continue;
            var end = block[offset..].IndexOf((byte)0);
            var text = Encoding.Latin1.GetString(block.Slice(offset, end < 0 ? block.Length - offset : end));
            table.TryAdd(key, text.Trim().Replace('\\', '/'));
        }
        return table;
    }

    private ReadOnlySpan<byte> Block(string name, string tag) =>
        entries.TryGetValue(Hash(name), out var e) && e.Size >= 8 && data.AsSpan(e.Offset, 4).SequenceEqual(Encoding.ASCII.GetBytes(tag))
            ? data.AsSpan(e.Offset, e.Size)
            : default;

    private static uint U32(ReadOnlySpan<byte> block, int at) => BinaryPrimitives.ReadUInt32LittleEndian(block[at..]);

    public static uint Hash(string name)
    {
        uint seed1 = 0x7FED7FED, seed2 = 0xEEEEEEEE;
        foreach (var c in Encoding.ASCII.GetBytes(name.ToUpperInvariant()))
        {
            seed1 = Crypt[c] ^ (seed1 + seed2);
            seed2 = c + seed1 + seed2 + (seed2 << 5) + 3;
        }
        return seed1;
    }

    private static uint[] Decrypt(ReadOnlySpan<byte> bytes, uint key)
    {
        var words = new uint[bytes.Length / 4];
        uint seed = 0xEEEEEEEE;
        for (var i = 0; i < words.Length; i++)
        {
            seed += Crypt[0x400 + (key & 0xFF)];
            var word = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(i * 4)..]) ^ (key + seed);
            words[i] = word;
            key = ((~key << 0x15) + 0x11111111) | (key >> 0x0B);
            seed = word + seed + (seed << 5) + 3;
        }
        return words;
    }

    private static uint[] CryptTable()
    {
        var table = new uint[0x500];
        uint seed = 0x00100001;
        for (var i = 0; i < 0x100; i++)
            for (var j = i; j < 0x500; j += 0x100)
            {
                seed = (seed * 125 + 3) % 0x2AAAAB;
                var high = (seed & 0xFFFF) << 16;
                seed = (seed * 125 + 3) % 0x2AAAAB;
                table[j] = high | (seed & 0xFFFF);
            }
        return table;
    }
}
