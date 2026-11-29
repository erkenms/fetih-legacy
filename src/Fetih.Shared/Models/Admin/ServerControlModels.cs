namespace Fetih.Shared.Models.Admin;

public enum ShutdownMode
{
    Shutdown,
    Restart,
}

public class ServerControlState
{
    public bool MaintenanceEnabled { get; set; }
    public string MaintenanceMessage { get; set; } = string.Empty;
    public string Motd { get; set; } = string.Empty;
    public bool ShutdownPending { get; set; }
    public ShutdownMode? ShutdownMode { get; set; }
    public DateTime? ShutdownAt { get; set; }
    public string ShutdownReason { get; set; } = string.Empty;
    public int OnlinePlayers { get; set; }
    public int OnlineNonGmPlayers { get; set; }
    public string Version { get; set; } = string.Empty;
}

public class ShutdownArgs : AdminArgs
{
    public ShutdownMode Mode { get; set; }
    public int Seconds { get; set; }
    public string Reason { get; set; }
}

public class MaintenanceArgs : AdminArgs
{
    public bool Enabled { get; set; }
    public string Message { get; set; }
    public bool KickNonGm { get; set; }
}

public class MotdArgs : AdminArgs
{
    public string Text { get; set; }
}

public class GuildWarState
{
    public bool Active { get; set; }
    public uint HolderGuildID { get; set; }
    public uint WinnerGuildID { get; set; }
    public bool RewardClaimed { get; set; }
    public DateTime? WonAt { get; set; }
    public string Schedule { get; set; }
    public uint PoleLife { get; set; }
    public uint PoleMaxLife { get; set; }
    public uint LeftGateLife { get; set; }
    public uint RightGateLife { get; set; }
    public uint GateMaxLife { get; set; }
    public bool LeftGateOpen { get; set; }
    public bool RightGateOpen { get; set; }
    public List<GuildWarScore> Scores { get; set; } = new();
}

public class GuildWarScore
{
    public uint GuildID { get; set; }
    public string Name { get; set; }
    public ulong Score { get; set; }
}

public class GuildArgs : AdminArgs { public uint GuildID { get; set; } }
public class BoardPostArgs : AdminArgs { public ushort Channel { get; set; } public uint CharacterID { get; set; } }
