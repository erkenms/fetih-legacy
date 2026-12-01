namespace Fetih.Game.Packets;

// A spell's effect as others see it:
// 4 caster, 8 x, 10 y, 12 magic type u16, 14 magic level u16, 16 target count, then 32 bytes
// per target: 0 ID, 4 damage, 8 hit (1), 12 activation type, 16 activation value,
// 20 knockback X, 24 knockback Y, 28 flags; and 32 bytes of zeros at the end.
public sealed class MsgMagicEffect : MsgBase<Client>
{
    // The Revive spell's effect: the client also leaves its dead state on it
    public const ushort Revive = 1050;

    public readonly record struct TargetEntry(uint ID, uint Damage, uint X = 0, uint Y = 0)
    {
        public static implicit operator TargetEntry((uint ID, uint Damage) pair) => new TargetEntry(pair.ID, pair.Damage);
    }

    public uint CasterID { get; set; }
    public ushort X { get; set; }
    public ushort Y { get; set; }
    public ushort MagicType { get; set; }
    public ushort MagicLevel { get; set; }
    public List<TargetEntry> Targets { get; } = new List<TargetEntry>();

    public MsgMagicEffect(uint caster, ushort x, ushort y, ushort magicType)
    {
        base.Type = PacketType.MsgMagicEffect;
        this.CasterID = caster;
        this.X = x;
        this.Y = y;
        this.MagicType = magicType;
    }

    public override byte[] Encode()
    {
        var writer = new PacketWriter();
        writer.Write((ushort)base.Type);
        writer.Write(this.CasterID);
        writer.Write(this.X);
        writer.Write(this.Y);
        writer.Write(this.MagicType);
        writer.Write(this.MagicLevel);
        writer.Write((uint)this.Targets.Count);
        foreach (var t in this.Targets)
        {
            writer.Write(t.ID);
            writer.Write(t.Damage);
            writer.Write(1u);
            writer.Write(0u);
            writer.Write(0u);
            writer.Write(t.X);
            writer.Write(t.Y);
            writer.Write(0u);
        }
        writer.Write(new byte[32]);
        return writer.ToArray();
    }
}
