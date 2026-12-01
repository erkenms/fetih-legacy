namespace Fetih.Game.Tests.Combat;

using Fetih.Game.Combat;
using Fetih.Game.Magic;
using Fetih.Game.World;
using Xunit;

public class HitTimingTests
{
    [Fact]
    public void InstantSpellsWaitFrameMarginNotIntoneDuration()
    {
        var thunder = new MagicEffect(Represent: 1, TargetDelay: 0, WoundDelay: 0, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0, Intone: 500);
        var spell = new MagicType { Type = 1000, Sort = MagicSort.Attack };

        Assert.Equal(TimeSpan.FromMilliseconds(Casting.HitFrameMarginMs),
            Casting.HitShownAfter(thunder, spell, 100, 100, 105, 100, 105, 100));
    }

    [Fact]
    public void WoundDelayAndTargetDelaySumForTargetWound()
    {
        var fireMeteor = new MagicEffect(Represent: 1, TargetDelay: 500, WoundDelay: 500, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0);
        var dragonWhirl = new MagicEffect(Represent: 1, TargetDelay: 0, WoundDelay: 500, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0);

        Assert.Equal(TimeSpan.FromMilliseconds(1000 + Casting.HitFrameMarginMs),
            Casting.HitShownAfter(fireMeteor, new MagicType { Type = 1180, Sort = MagicSort.Attack }, 100, 100, 105, 100, 105, 100));
        Assert.Equal(TimeSpan.FromMilliseconds(500 + Casting.HitFrameMarginMs),
            Casting.HitShownAfter(dragonWhirl, new MagicType { Type = 11230, Sort = MagicSort.DragonWhirl }, 100, 100, 105, 100, 105, 100));
    }

    [Fact]
    public void ArrowFlightMatchesClientDrawAndSpeed()
    {
        double dist = Movement.WorldDistance(100, 100, 110, 100);
        double expectedMs = 800.0 + dist / 1600.0 * 1000.0;

        Assert.Equal(expectedMs, Attacks.ArrowFlightMs(100, 100, 110, 100), precision: 3);

        var scatter = new MagicEffect(Represent: MagicEffect.ArrowFan, TargetDelay: 0, WoundDelay: 0, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0);
        Assert.Equal(expectedMs + Casting.HitFrameMarginMs,
            Casting.HitShownAfter(scatter, new MagicType { Type = 8001, Sort = MagicSort.Fan }, 100, 100, 110, 100, 110, 100).TotalMilliseconds,
            precision: 3);

        var rapidFire = new MagicEffect(Represent: MagicEffect.MultiArrow, TargetDelay: 0, WoundDelay: 0, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0);
        Assert.Equal(expectedMs + 4 * 150 + Casting.HitFrameMarginMs,
            Casting.HitShownAfter(rapidFire, new MagicType { Type = 8000, Level = 3, Sort = MagicSort.Attack }, 100, 100, 110, 100, 110, 100).TotalMilliseconds,
            precision: 3);
    }

    [Fact]
    public void ShotAndBumpArrowUseFlightTimeNotIntone()
    {
        var fireball = new MagicEffect(Represent: MagicEffect.Shot, TargetDelay: 0, WoundDelay: 0, Traces: true,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0, Intone: 1500);
        var starArrow = new MagicEffect(Represent: MagicEffect.BumpArrow, TargetDelay: 0, WoundDelay: 0, Traces: true,
            TraceDelay: 0, TraceSpeed: 50, TraceAcceleration: 300, HitGap: 0, Intone: 500);

        var fb = Casting.HitShownAfter(fireball, new MagicType { Type = 1150, Sort = MagicSort.Attack }, 100, 100, 103, 100, 103, 100);
        var sa = Casting.HitShownAfter(starArrow, new MagicType { Type = 10313, Sort = MagicSort.StarArrow }, 100, 100, 106, 100, 106, 100);

        Assert.InRange(fb.TotalMilliseconds, 500, 600);
        Assert.InRange(sa.TotalMilliseconds, 800, 1000);
    }

    [Fact]
    public void ThrownBombsComboAndLiftFollowClientRules()
    {
        int dist = (int)Movement.WorldDistance(100, 100, 104, 100);
        var toxicFog = new MagicEffect(Represent: MagicEffect.Thrown, TargetDelay: 0, WoundDelay: 800, Traces: true,
            TraceDelay: 300, TraceSpeed: 1, TraceAcceleration: 20, HitGap: 0);
        Assert.Equal(TimeSpan.FromMilliseconds(800 + 300 + dist + Casting.HitFrameMarginMs),
            Casting.HitShownAfter(toxicFog, new MagicType { Type = 6001, Sort = MagicSort.GroundSting }, 100, 100, 104, 100, 104, 100));

        var galeBomb = new MagicEffect(Represent: MagicEffect.Thrown, TargetDelay: 0, WoundDelay: 0, Traces: true,
            TraceDelay: 250, TraceSpeed: 2, TraceAcceleration: 20, HitGap: 0);
        Assert.Equal(TimeSpan.FromMilliseconds(250 + 2 * dist - 200 + Casting.HitFrameMarginMs),
            Casting.HitShownAfter(galeBomb, new MagicType { Type = 11070, Sort = MagicSort.GaleBomb }, 100, 100, 104, 100, 104, 100));

        var combo = new MagicEffect(Represent: MagicEffect.Combo, TargetDelay: 0, WoundDelay: 0, Traces: false,
            TraceDelay: 300, TraceSpeed: 100, TraceAcceleration: 0, HitGap: 300);
        Assert.Equal(TimeSpan.FromMilliseconds(600 + Casting.HitFrameMarginMs),
            Casting.HitShownAfter(combo, new MagicType { Type = 10490, Sort = MagicSort.TripleAttack }, 100, 100, 101, 100, 101, 100, hitCount: 3));

        var lift = new MagicEffect(Represent: MagicEffect.Lift, TargetDelay: 0, WoundDelay: 0, Traces: false,
            TraceDelay: 0, TraceSpeed: 100, TraceAcceleration: 300, HitGap: 0, LastTime: 1000);
        Assert.Equal(TimeSpan.Zero,
            Casting.HitShownAfter(lift, new MagicType { Type = 10415, Sort = MagicSort.WhirlwindKick }, 100, 100, 101, 100, 101, 100));
    }
}
