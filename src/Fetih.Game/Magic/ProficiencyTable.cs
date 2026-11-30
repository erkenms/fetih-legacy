namespace Fetih.Game.Magic;

// Weapon proficiency levels, by formula: reaching level n takes 150 x (n - 1) hits, up to
// 20. The client shows the needed hits from MsgWeaponSkill, so its
// ini/WeaponSkillLevelExp.ini doesn't need to match.
public sealed class ProficiencyTable
{
    public static IEnumerable<(ushort Level, uint Experience)> Curve() =>
        Enumerable.Range(1, 20).Select(n => ((ushort)n, (uint)(150 * (n - 1))));

    private readonly Dictionary<ushort, uint> ToReach;

    public ushort MaxLevel { get; }

    public ProficiencyTable(IEnumerable<(ushort Level, uint Experience)> levels)
    {
        this.ToReach = levels.ToDictionary(l => l.Level, l => l.Experience);
        this.MaxLevel = this.ToReach.Keys.DefaultIfEmpty().Max();
    }

    // Experience to go from this level to the next; 0 at the top. Level 1 needs none, so a
    // new proficiency (level 0) reaches it with its first experience.
    public uint Needed(ushort level) =>
        level < this.MaxLevel && this.ToReach.TryGetValue((ushort)(level + 1), out var exp) ? exp : 0;

    public (ushort Level, uint Experience) Gain(ushort level, uint experience, uint amount)
    {
        ulong total = (ulong)experience + amount;
        while (level < this.MaxLevel && total >= this.Needed(level))
        {
            total -= this.Needed(level);
            level++;
        }
        return (level, level >= this.MaxLevel ? 0 : (uint)total);
    }
}
