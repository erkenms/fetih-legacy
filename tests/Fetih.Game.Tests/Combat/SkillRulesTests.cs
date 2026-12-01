namespace Fetih.Game.Tests.Combat;

using Fetih.Game.Combat;
using Fetih.Game.Database.Models;
using Fetih.Game.Items;
using Fetih.Game.Magic;
using Fetih.Game.States;
using Xunit;

[Collection("KernelItemTypes")]
public class SkillRulesTests
{
    [Theory]
    [InlineData(MagicSort.RadiantPalm)]
    [InlineData(MagicSort.Line)]
    [InlineData(MagicSort.Fan)]
    [InlineData(MagicSort.Bomb)]
    [InlineData(MagicSort.WhirlwindKick)]
    [InlineData(MagicSort.ShurikenVortex)]
    public void DirectionalAndAoeSkillsHitTargetOnCastersOwnTile(MagicSort sort)
    {
        var spell = new MagicType
        {
            Sort = sort,
            Range = 5,
            Distance = 4,
        };

        Assert.True(Casting.InShape(spell, x: 100, y: 100, aimX: 101, aimY: 100, tx: 100, ty: 100));
    }

    [Fact]
    public void MonkAurasAndShieldBlockApplyToCombatStats()
    {
        var previous = Kernel.ItemTypes;
        Kernel.ItemTypes = new ItemTypeTable(Array.Empty<ItemType>());
        try
        {
            var now = DateTime.UtcNow;
            var until = now + TimeSpan.FromMinutes(1);
            var effects = new TimedStatus();
            effects.Set(StatusFlags.TyrantAura, until, now, power: 15);
            effects.Set(StatusFlags.FendAura, until, now, power: 10);
            effects.Set(StatusFlags.ShieldBlock, until, now, power: 20);

            var character = new DbCharacter(1, 1000001, "Monk") { Strength = 10 };
            var stats = Stats.Of(character, new Equipment(Array.Empty<DbItem>()), sub: null,
                transformation: null, effects, capped: false);

            Assert.Equal(15, stats.CriticalStrike);
            Assert.Equal(15, stats.SkillCriticalStrike);
            Assert.Equal(10, stats.Immunity);
            Assert.Equal(20, stats.Block);
        }
        finally
        {
            Kernel.ItemTypes = previous;
        }
    }

    [Fact]
    public void DefensiveStanceDoublesDefense()
    {
        var now = DateTime.UtcNow;
        var effects = new TimedStatus();
        effects.Set(StatusFlags.DefensiveStance, now + TimeSpan.FromMinutes(2), now, power: 30200);

        Assert.Equal(2000, Buffs.Defense(effects, 1000, now));
        Assert.Equal(StatusFlags.DefensiveStance, Buffs.StatusOf(11160));
        Assert.Equal(StatusFlags.ShieldBlock, Buffs.StatusOf(10470));
    }
}
