namespace Fetih.Game.Packets;

using Fetih.Game.Quests;

// 40 bytes: action u16 at 4 (0), padding, task ID u32 at 8, then seven i32 counters at
// 12..36 (counter n is [chk_quest id,n,...] in Questinfo.ini). The client sends it with the
// counters zeroed when it shows an accepted quest; the server answers it filled.
public sealed class MsgTaskDetailInfo : MsgBase<Client>
{
    public ushort Action { get; set; }
    public uint TaskID { get; set; }
    public int[] Counters { get; set; } = new int[DbTask.Counters];

    public MsgTaskDetailInfo() => base.Type = PacketType.MsgTaskDetailInfo;

    public MsgTaskDetailInfo(uint taskID, int[] counters) : this()
    {
        this.TaskID = taskID;
        this.Counters = counters;
    }

    public override void Decode(byte[] bytes)
    {
        var reader = new PacketReader(bytes);
        this.Length = reader.ReadUInt16();
        this.Type = (PacketType)reader.ReadUInt16();
        this.Action = reader.ReadUInt16();
        reader.ReadUInt16();
        this.TaskID = reader.ReadUInt32();
        for (int i = 0; i < DbTask.Counters && reader.BaseStream.Position + 4 <= bytes.Length; i++)
            this.Counters[i] = reader.ReadInt32();
    }

    public override byte[] Encode()
    {
        var writer = new PacketWriter();
        writer.Write((ushort)base.Type);
        writer.Write(this.Action);
        writer.Write((ushort)0);
        writer.Write(this.TaskID);
        for (int i = 0; i < DbTask.Counters; i++)
            writer.Write(i < this.Counters.Length ? this.Counters[i] : 0);
        return writer.ToArray();
    }

    public override Task ProcessAsync(Client client) => Questing.DetailAsync(client, this.TaskID);
}
