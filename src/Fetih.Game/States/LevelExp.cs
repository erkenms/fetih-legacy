namespace Fetih.Game.States;

public sealed class LevelExp
{
    public byte Level { get; init; }
    public ulong Experience { get; init; }

    // The minutes a level is meant to take; an EXP ball is worth BallTime of it
    public uint UpLevTime { get; init; }
}
