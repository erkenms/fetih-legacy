namespace Fetih.Game.Tests.Combat;

using System.Buffers.Binary;
using Fetih.Game.Combat;
using Fetih.Game.Database.Models;
using Fetih.Game.Items;
using Fetih.Game.Magic;
using Fetih.Game.Packets;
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

    [Fact]
    public void RadiantPalmHitsBroadLineCorridor()
    {
        var spell = new MagicType
        {
            Sort = MagicSort.RadiantPalm,
            Distance = 4,
            Range = 4,
        };

        Assert.True(Casting.InShape(spell, x: 100, y: 100, aimX: 104, aimY: 100, tx: 102, ty: 100));
        Assert.True(Casting.InShape(spell, x: 100, y: 100, aimX: 104, aimY: 100, tx: 102, ty: 101));
        Assert.True(Casting.InShape(spell, x: 100, y: 100, aimX: 104, aimY: 100, tx: 102, ty: 99));
        Assert.False(Casting.InShape(spell, x: 100, y: 100, aimX: 104, aimY: 100, tx: 102, ty: 102));
        Assert.False(Casting.InShape(spell, x: 100, y: 100, aimX: 104, aimY: 100, tx: 105, ty: 100));
    }

    [Fact]
    public void SpecialArrowsProvideExpectedEffects()
    {
        var now = DateTime.UtcNow;

        Assert.Equal(100u, SpecialArrows.BonusDamage(1050000, 100));
        Assert.Equal(150u, SpecialArrows.BonusDamage(1050023, 100));
        Assert.Equal(((ushort)1000, 50u), SpecialArrows.BoltOf(1050030));
        Assert.Equal(((ushort)1001, 250u), SpecialArrows.BoltOf(1050033));
        Assert.Null(SpecialArrows.BoltOf(1050000));

        var poison = SpecialArrows.PoisonOf(1050043, now);
        Assert.NotNull(poison);
        Assert.Equal(StatusFlags.Poisoned, poison.Status);
        Assert.Equal(12, poison.Percent);
        Assert.Null(SpecialArrows.PoisonOf(1050000, now));

        Assert.Equal(TimeSpan.FromSeconds(4), SpecialArrows.FreezeOf(1050052));
        Assert.Equal(TimeSpan.Zero, SpecialArrows.FreezeOf(1050000));
    }

    [Fact]
    public void MagicEffectEncodesKnockbackTargetCoords()
    {
        var packet = new MsgMagicEffect(1000001, 200, 200, 11070);
        packet.Targets.Add(new MsgMagicEffect.TargetEntry(400001, 1234, 206, 204));

        var bytes = packet.Encode();
        Assert.Equal(20 + 32 + 32, bytes.Length);
        Assert.Equal(400001u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20)));
        Assert.Equal(1234u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24)));
        Assert.Equal(206u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)));
        Assert.Equal(204u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(44)));
    }
}
