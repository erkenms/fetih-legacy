namespace Fetih.Game.States;

// Character levels, by formula: a level takes 5 + level minutes (its up-level time, so
// rewards can be a share of a level) and 100 x level x (level + 5) experience. Levels stop at
// 140. The client build writes the same numbers into ini/levexp.dat for the EXP bar.
public sealed class ExperienceTable
{
    public const byte Cap = 140;

    public static IEnumerable<LevelExp> Curve() =>
        Enumerable.Range(1, Cap - 1).Select(l => new LevelExp
        {
            Level = (byte)l,
            Experience = 100UL * (ulong)l * (ulong)(l + 5),
            UpLevTime = (uint)(l + 5),
        });

    private readonly Dictionary<byte, ulong> Required;
    private readonly Dictionary<byte, uint> UpLevTime;

    // Minutes of a level an EXP ball is worth: about what TQ's table made it at level 100
    public const double BallTime = 20;

    public ExperienceTable(IEnumerable<LevelExp> rows)
    {
        var listed = rows.ToList();
        this.Required = listed.Where(r => r.Experience > 0).ToDictionary(r => r.Level, r => r.Experience);
        this.UpLevTime = listed.Where(r => r.UpLevTime > 0).ToDictionary(r => r.Level, r => r.UpLevTime);
        byte level = 1;
        while (this.Required.ContainsKey(level))
            level++;
        this.MaxLevel = level;
    }

    // The first level without a row; a gap in the table caps leveling there
    public byte MaxLevel { get; }

    public int Count => this.Required.Count;

    public bool TryGetRequired(byte level, out ulong experience)
    {
        experience = 0;
        return level < this.MaxLevel && this.Required.TryGetValue(level, out experience);
    }

    // The experience worth this much level-up time (BallTime per EXP ball), counted from
    // the level and experience given, through the levels it would gain
    public ulong ExperienceOfTime(byte level, ulong experience, double time)
    {
        ulong amount = 0;
        while (time > 0 && this.TryGetRequired(level, out var required) &&
            this.UpLevTime.TryGetValue(level, out var upLevTime))
        {
            ulong left = required > experience ? required - experience : 0;
            double leftTime = (double)left / required * upLevTime;
            if (time < leftTime)
                return amount + (ulong)(time / upLevTime * required);
            time -= leftTime;
            amount += left;
            experience = 0;
            level++;
        }
        return amount;
    }

    public double TimeOfExperience(byte level, ulong amount) =>
        this.TryGetRequired(level, out var required) && this.UpLevTime.TryGetValue(level, out var upLevTime)
            ? (double)amount / required * upLevTime
            : 0;

    // At the cap the experience stays at zero: there is no next level for it to count toward
    public (byte Level, ulong Experience) Gain(byte level, ulong experience, ulong amount)
    {
        experience = ulong.MaxValue - experience < amount ? ulong.MaxValue : experience + amount;
        while (this.TryGetRequired(level, out var required) && experience >= required)
        {
            experience -= required;
            level++;
        }

        if (level >= this.MaxLevel)
            experience = 0;
        return (level, experience);
    }
}
