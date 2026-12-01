namespace Fetih.Game.Tests.Combat;

using Fetih.Game.Database.Models;
using Fetih.Game.Items;
using Fetih.Game.Magic;
using Xunit;

[Collection("KernelItemTypes")]
public class ScatterTests
{
    private static MagicType Scatter(ushort level) => new()
    {
        Type = 8001,
        Sort = MagicSort.Fan,
        Level = level,
        Range = (uint)(8 + level),
        Distance = (uint)(15 + level),
        WeaponSubtype = 500,
        UseItem = 50,
        UseItemCount = (ushort)(level < 3 ? 2 : 3),
    };

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 16)]
    [InlineData(2, 17)]
    [InlineData(3, 18)]
    [InlineData(4, 19)]
    [InlineData(5, 20)]
    public void ScatterUsesDistanceByLevel(ushort level, int expectedDistance)
    {
        var spell = Scatter(level);
        Assert.True(Casting.InShape(spell, 100, 100, 110, 100, 100 + expectedDistance, 100));
        Assert.False(Casting.InShape(spell, 100, 100, 110, 100, 100 + expectedDistance + 1, 100));
    }

    // Total angles 165°, 168°, 171°, 174°, 177°, 180° -> half-angles 82.5°, 84°, 85.5°, 87°, 88.5°, 90°
    [Theory]
    [InlineData(0, 2, 15, 1, 8)]    // 82.41° in, 82.87° out (half 82.5°)
    [InlineData(1, 1, 9, 1, 10)]    // 83.66° in, 84.29° out (half 84.0°)
    [InlineData(2, 1, 12, 1, 13)]   // 85.24° in, 85.60° out (half 85.5°)
    [InlineData(3, 1, 18, 1, 20)]   // 86.82° in, 87.14° out (half 87.0°) - distance 18; use (1,18) vs (0,15)=90°
    [InlineData(4, 1, 19, 0, 15)]   // 86.99° in, 90.00° out (half 88.5°)
    [InlineData(5, 0, 15, -1, 15)]  // 90.00° in, 93.81° out (half 90.0°)
    public void ScatterWidensFrom165To180Degrees(ushort level, int inDx, int inDy, int outDx, int outDy)
    {
        var spell = Scatter(level);
        Assert.True(Casting.InShape(spell, 100, 100, 110, 100, 100 + inDx, 100 + inDy));
        Assert.False(Casting.InShape(spell, 100, 100, 110, 100, 100 + outDx, 100 + outDy));
    }

    [Fact]
    public void MeleeFanKeepsRangeAnd120DegreeCone()
    {
        var wideStrike = new MagicType
        {
            Type = 1250,
            Sort = MagicSort.Fan,
            Level = 5,
            Range = 5,
            Distance = 9,
            WeaponSubtype = 510,
        };
        Assert.True(Casting.InShape(wideStrike, 100, 100, 105, 100, 105, 100));
        Assert.False(Casting.InShape(wideStrike, 100, 100, 105, 100, 106, 100));
        // 53° inside ±60°, 72° outside ±60°
        Assert.True(Casting.InShape(wideStrike, 100, 100, 105, 100, 103, 104));
        Assert.False(Casting.InShape(wideStrike, 100, 100, 105, 100, 101, 103));
    }

    [Fact]
    public void PartialQuiverIsAcceptedForMultiArrowSpell()
    {
        var spell = Scatter(level: 5); // UseItemCount = 3
        var oneArrow = new DbItem { ItemID = 1, TypeID = 1050000, Position = (byte)ItemPosition.LeftHand, Amount = 1 };
        var empty = new DbItem { ItemID = 2, TypeID = 1050000, Position = (byte)ItemPosition.LeftHand, Amount = 0 };

        Assert.Same(oneArrow, Casting.ItemToUse(new Equipment(new[] { oneArrow }), spell));
        Assert.Null(Casting.ItemToUse(new Equipment(new[] { empty }), spell));
        Assert.Null(Casting.ItemToUse(new Equipment(Array.Empty<DbItem>()), spell));
    }

    [Fact]
    public void NextQuiverPrefersSameTypeAndSmallestUsableStack()
    {
        var previous = Kernel.ItemTypes;
        Kernel.ItemTypes = new ItemTypeTable(new[]
        {
            new ItemType { ID = 1050000, Name = "LuckyArrow", RequiredLevel = 1, AttackRange = 25 },
            new ItemType { ID = 1050020, Name = "DeftArrow", RequiredLevel = 15, AttackRange = 25 },
            new ItemType { ID = 1050052, Name = "MagicArrow", RequiredLevel = 120, AttackRange = 25 },
        });
        try
        {
            var character = new DbCharacter(1, 1000001, "Archer") { Level = 50 };
            var luckyFull = new DbItem { ItemID = 1, TypeID = 1050000, Amount = 500 };
            var deftFull = new DbItem { ItemID = 2, TypeID = 1050020, Amount = 500 };
            var deftPartial = new DbItem { ItemID = 3, TypeID = 1050020, Amount = 40 };
            var tooHigh = new DbItem { ItemID = 4, TypeID = 1050052, Amount = 10 };

            var bag = new Inventory(new[] { luckyFull, deftFull, deftPartial, tooHigh });
            Assert.Same(deftPartial, Quivers.NextQuiver(bag, character, skills: null, preferredTypeID: 1050020));
            Assert.Same(luckyFull, Quivers.NextQuiver(bag, character, skills: null, preferredTypeID: 1050000));
            // Falls back to another usable arrow type, skipping arrows above required level
            Assert.Same(deftPartial, Quivers.NextQuiver(new Inventory(new[] { deftPartial, tooHigh }), character, skills: null, preferredTypeID: 1050000));
            Assert.Null(Quivers.NextQuiver(new Inventory(new[] { tooHigh }), character, skills: null, preferredTypeID: 1050052));
        }
        finally
        {
            Kernel.ItemTypes = previous;
        }
    }
}
