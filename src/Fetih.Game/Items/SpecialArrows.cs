namespace Fetih.Game.Items;

using Fetih.Game.Combat;
using Fetih.Game.Magic;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

// Specialty arrow effects from itemtype.dat:
// 1050020-1050023 Penetrate heart (bonus physical damage)
// 1050030-1050033 Call thunderbolt / firebolt (bonus elemental bolt)
// 1050040-1050043 Poison enemy (Poisoned DoT)
// 1050050-1050052 Freeze enemy stiff (Stun)
public static class SpecialArrows
{
    public static uint BonusDamage(uint arrowTypeID, uint damage)
    {
        if (damage == 0)
            return 0;
        int pct = arrowTypeID switch
        {
            1050020 => 120,
            1050021 => 130,
            1050022 => 140,
            1050023 => 150,
            _ => 100,
        };
        return pct == 100 ? damage : (uint)Math.Min(uint.MaxValue, (ulong)damage * (uint)pct / 100);
    }

    public static (ushort SpellType, uint ExtraDamage)? BoltOf(uint arrowTypeID) => arrowTypeID switch
    {
        1050030 => (1000, 50),
        1050031 => (1001, 100),
        1050032 => (1001, 150),
        1050033 => (1001, 250),
        _ => null,
    };

    public static Poisoning PoisonOf(uint arrowTypeID, DateTime now)
    {
        int pct = arrowTypeID switch
        {
            1050040 => 5,
            1050041 => 8,
            1050042 => 10,
            1050043 => 12,
            _ => 0,
        };
        if (pct == 0)
            return null;
        var interval = TimeSpan.FromSeconds(3);
        return new Poisoning
        {
            Status = StatusFlags.Poisoned,
            Percent = pct,
            Interval = interval,
            Left = 5,
            NextAt = now + interval,
        };
    }

    public static TimeSpan FreezeOf(uint arrowTypeID) => arrowTypeID switch
    {
        1050050 => TimeSpan.FromSeconds(2),
        1050051 => TimeSpan.FromSeconds(3),
        1050052 => TimeSpan.FromSeconds(4),
        _ => TimeSpan.Zero,
    };

    public static async Task OnMonsterHitAsync(Client client, Monster monster, ushort x, ushort y,
        uint arrowTypeID, DateTime now)
    {
        if (client.Character == null || !monster.Alive)
            return;
        if (BoltOf(arrowTypeID) is var (spellType, extra))
        {
            var (dealt, killed) = monster.Damage(extra, client.ID, now);
            var effect = new MsgMagicEffect(client.ID, x, y, spellType);
            effect.Targets.Add((monster.Identity, extra));
            await Attacks.SendAroundAsync(client, monster, effect);
            if (killed)
                await Attacks.AfterMonsterHitAsync(client, monster, x, y, dealt, true);
            return;
        }
        if (monster.Type.Boss || monster.IsGuard)
            return;
        if (PoisonOf(arrowTypeID, now) is { } poison)
            await Poison.StartAsync(monster, poison);
        else if (FreezeOf(arrowTypeID) is var freeze && freeze > TimeSpan.Zero && monster.Stun(now + freeze))
            foreach (var other in Monsters.PlayersInView(monster))
                await other.SendAsync(new MsgUserAttrib(monster.Identity, AttributeType.Status, monster.Status(now)));
    }

    // Runs on the target player's queue when the arrow lands
    public static async Task OnPlayerHitAsync(Client attacker, Client target, uint arrowTypeID, DateTime now)
    {
        if (attacker.Character == null || target.Character == null || target.Life.Dead || target.Map != attacker.Map)
            return;
        if (BoltOf(arrowTypeID) is var (spellType, extra))
        {
            var effect = new MsgMagicEffect(attacker.ID, target.Character.X, target.Character.Y, spellType);
            effect.Targets.Add((target.ID, extra));
            await target.SendAsync(effect);
            await Movement.SendToViewAsync(target, effect);
            await Attacks.DamagePlayerAsync(attacker, target, extra, "arrow_bolt");
            return;
        }
        if (PoisonOf(arrowTypeID, now) is { } poison)
            await Poison.StartAsync(target, poison, now);
        else if (FreezeOf(arrowTypeID) is var freeze && freeze > TimeSpan.Zero)
        {
            Attacks.Stop(target);
            target.Effects.Set(StatusFlags.Stun, now + freeze, now);
            await Pking.SendStatusAsync(target);
        }
    }
}
