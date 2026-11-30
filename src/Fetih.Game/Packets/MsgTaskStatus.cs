namespace Fetih.Game.Packets;

using Fetih.Game.Quests;

// 8 + 12n bytes, at most 80 entries: action u16 at 4, entry count u16 at 6, then from 8
// each entry is a task ID u32, a status u16 at +4 (2 bytes padding) and the seconds left
// i32 at +8. Client: 3 at game start lists every quest in its Questinfo.ini, 1 accepts one,
// 4 with status 5 says a timed one ran out. Server: 3 status list, 1 accepted, 2 given up,
// 4 completed, 8 failed, 9 restarted.
public sealed class MsgTaskStatus : MsgBase<Client>
{
    public const int MaxEntries = 80;

    public StatusAction Action { get; set; }
    public List<Entry> Entries { get; set; } = new List<Entry>();

    public MsgTaskStatus() => base.Type = PacketType.MsgTaskStatus;

    public MsgTaskStatus(StatusAction action, params Entry[] entries) : this()
    {
        this.Action = action;
        this.Entries = entries.ToList();
    }

    public override void Decode(byte[] bytes)
    {
        var reader = new PacketReader(bytes);
        this.Length = reader.ReadUInt16();
        this.Type = (PacketType)reader.ReadUInt16();
        this.Action = (StatusAction)reader.ReadUInt16();
        ushort count = reader.ReadUInt16();
        int fit = (bytes.Length - 8) / 12;
        this.Entries = new List<Entry>();
        for (int i = 0; i < Math.Min(count, fit); i++)
        {
            uint id = reader.ReadUInt32();
            ushort status = reader.ReadUInt16();
            reader.ReadUInt16();
            int time = reader.ReadInt32();
            this.Entries.Add(new Entry(id, status, time));
        }
    }

    public override byte[] Encode()
    {
        var writer = new PacketWriter();
        writer.Write((ushort)base.Type);
        writer.Write((ushort)this.Action);
        writer.Write((ushort)this.Entries.Count);
        foreach (var entry in this.Entries)
        {
            writer.Write(entry.TaskID);
            writer.Write(entry.Status);
            writer.Write((ushort)0);
            writer.Write(entry.Time);
        }
        return writer.ToArray();
    }

    public override Task ProcessAsync(Client client)
    {
        switch (this.Action)
        {
            case StatusAction.Query:
                return Questing.QueryAsync(client, this.Entries.Select(e => e.TaskID));
            case StatusAction.Accept when this.Entries.Count == 1:
                return Questing.AcceptAsync(client, this.Entries[0].TaskID);
            case StatusAction.Complete when this.Entries.Count == 1 && this.Entries[0].Status == (ushort)QuestStatus.Failed:
                return Questing.TimedOutAsync(client, this.Entries[0].TaskID);
        }
        LogEvents.For<MsgTaskStatus>(LogEvents.PacketUnhandled).Warning(
            "Unhandled packet {PacketType} action {Action} ({Length} bytes)",
            this.Type, this.Action, this.Length);
        return Task.CompletedTask;
    }

    public readonly record struct Entry(uint TaskID, ushort Status, int Time = 0);

    public enum StatusAction : ushort
    {
        Accept = 1,
        GiveUp = 2,
        Query = 3,
        Complete = 4,
        Fail = 8,
        Restart = 9,
    }
}
