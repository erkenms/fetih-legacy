namespace Fetih.Shared.Models.Admin;

public class ServerState
{
    public DateTime StartedAt { get; set; }
    public double UptimeSeconds { get; set; }
    public int Connections { get; set; }
    public int Players { get; set; }
    public int MapsLoaded { get; set; }
    public int Monsters { get; set; }
    public int MonstersAlive { get; set; }
    public int GroundItems { get; set; }
    public int Booths { get; set; }
    public int BroadcastQueue { get; set; }
    public double MonsterTickMilliseconds { get; set; }
    public double SlowestMonsterTickMilliseconds { get; set; }
    public long WorkingSetBytes { get; set; }
}

public class OnlinePlayer
{
    public uint CharacterID { get; set; }
    public uint AccountID { get; set; }
    public string Name { get; set; }
    public byte Level { get; set; }
    public byte Class { get; set; }
    public byte Rebirths { get; set; }
    public uint MapID { get; set; }
    public ushort X { get; set; }
    public ushort Y { get; set; }
    public ushort PkPoints { get; set; }
    public ushort Authority { get; set; }
    public string IPAddress { get; set; }
    public DateTime? LoggedInAt { get; set; }
}
