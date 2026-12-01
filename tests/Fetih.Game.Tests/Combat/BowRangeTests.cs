namespace Fetih.Game.Tests.Combat;

using Fetih.Game.Combat;
using Fetih.Game.Database.Models;
using Fetih.Game.Items;
using Fetih.Game.World;
using Xunit;

[Collection("KernelItemTypes")]
public class BowRangeTests
{
    private static readonly ItemType Arrow = new() { ID = 1050000, Name = "LuckyArrow", AttackRange = 25, AttackSpeed = 1000 };
    private static readonly ItemType LuckyBow = new() { ID = 500301, Name = "LuckyBow", AttackRange = 8, AttackSpeed = 1000 };
    private static readonly ItemType BambooBowNormal = new() { ID = 500003, Name = "BambooBow", AttackRange = 8, AttackSpeed = 1000 };
    private static readonly ItemType BambooBowSuper = new() { ID = 500009, Name = "BambooBow", AttackRange = 16, AttackSpeed = 1000 };
    private static readonly ItemType AncientBowNormal = new() { ID = 500203, Name = "AncientBow", AttackRange = 14, AttackSpeed = 500 };
    private static readonly ItemType AncientBowSuper = new() { ID = 500209, Name = "AncientBow", AttackRange = 21, AttackSpeed = 500 };
    private static readonly ItemType ShadowBowSuper = new() { ID = 500329, Name = "ShadowBow", AttackRange = 25, AttackSpeed = 500 };
    private static readonly ItemType Spear = new() { ID = 560339, Name = "BattleSpear", AttackRange = 2, AttackSpeed = 1111 };
    private static readonly ItemType Shield = new() { ID = 900000, Name = "Shield", AttackRange = 1 };

    [Theory]
    [InlineData(500301u, 8, 16)]
    [InlineData(500003u, 8, 16)]
    [InlineData(500009u, 16, 20)]
    [InlineData(500203u, 14, 19)]
    [InlineData(500209u, 21, 23)]
    [InlineData(500329u, 25, 25)]
    public void BowRangeAveragesBowAndArrows(uint bowId, ushort bowRange, int expectedRange)
    {
        var bow = new ItemType { ID = bowId, AttackRange = bowRange };
        Assert.Equal(expectedRange, Stats.AttackRange(bow, Arrow));
    }

    [Fact]
    public void TwoHandedWithShieldKeepsRightHandRange()
    {
        Assert.Equal(2, Stats.AttackRange(Spear, Shield));
    }

    [Fact]
    public void TransformedAndUnarmedUseRangeOne()
    {
        Assert.Equal(1, Stats.AttackRange(LuckyBow, Arrow, transformed: true));
        Assert.Equal(1, Stats.AttackRange(null, null));
    }

    [Fact]
    public void StatsOfLoadsAveragedBowRangeAndChebyshevBoundary()
    {
        var previous = Kernel.ItemTypes;
        Kernel.ItemTypes = new ItemTypeTable(new[] { Arrow, LuckyBow, BambooBowNormal, BambooBowSuper, AncientBowNormal, AncientBowSuper, ShadowBowSuper });
        try
        {
            var character = new DbCharacter(1, 1000001, "Archer") { Strength = 10 };
            var arrows = new DbItem { ItemID = 2, TypeID = Arrow.ID, Position = (byte)ItemPosition.LeftHand, Amount = 100 };
            var equipment = new Equipment(new[]
            {
                new DbItem { ItemID = 1, TypeID = LuckyBow.ID, Position = (byte)ItemPosition.RightHand, Amount = 100, AmountLimit = 100 },
                arrows,
            });

            var stats = Stats.Of(character, equipment, sub: null, transformation: null, effects: null, capped: false);
            Assert.True(stats.Bow);
            Assert.Equal(16, stats.Range);

            // Client range (16) and RangeSlack (17) pass on both axis-aligned and diagonal Chebyshev distance
            Assert.Null(Attacks.WeaponProblem(stats, shooting: true, arrows, MonsterAI.Distance(100, 100, 116, 100)));
            Assert.Null(Attacks.WeaponProblem(stats, shooting: true, arrows, MonsterAI.Distance(100, 100, 116, 116)));
            Assert.Null(Attacks.WeaponProblem(stats, shooting: true, arrows, MonsterAI.Distance(100, 100, 117, 100)));
            Assert.Equal("too_far", Attacks.WeaponProblem(stats, shooting: true, arrows, MonsterAI.Distance(100, 100, 118, 100)));
            Assert.Equal("too_far", Attacks.WeaponProblem(stats, shooting: true, arrows, MonsterAI.Distance(100, 100, 100, 118)));
            Assert.Equal("no_arrows", Attacks.WeaponProblem(stats, shooting: true, arrows: null, MonsterAI.Distance(100, 100, 105, 100)));
        }
        finally
        {
            Kernel.ItemTypes = previous;
        }
    }
}
