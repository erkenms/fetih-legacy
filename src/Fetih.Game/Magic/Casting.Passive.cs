namespace Fetih.Game.Magic;

using Fetih.Game.Combat;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

public static partial class Casting
{
    // A learned weapon skill for a weapon in hand may go off instead of a melee swing, at
    // its percent; false if none did
    public static async Task<bool> TryPassiveAsync(Client client, uint targetID, ushort x, ushort y, DateTime now)
    {
        if (await TryWindstormAsync(client, targetID, x, y, now))
            return true;
        foreach (var (type, learned) in client.Skills.AllSpells())
        {
            // Windstorm shares Triple Attack's sort, 55, and went off above if at all
            if (type == Pirates.Windstorm || !Kernel.Magics.TryGet(type, learned.Level, out var spell) || !spell.IsPassive ||
                spell.WeaponSubtype == 0 || !Holds(client, spell.WeaponSubtype))
                continue;
            if (spell.Sort == MagicSort.TripleAttack)
            {
                if (Random.Shared.Next(TripleAttackOdds(client, targetID)) >= spell.Percent)
                    continue;
                // The swing already checked reach; magictype's Distance=0 would otherwise reject targets 2+ tiles away
                var swing = spell with { Power = MagicType.PercentBase + 100, Distance = ushort.MaxValue };
                return await AttackAsync(client, swing, targetID, x, y, now, passive: true, hits: 3, swing: true);
            }
            // Gaping Wounds leaves bosses and guards to the plain swing
            if (spell.Sort == MagicSort.DecLife && IsBossOrGuard(client, targetID))
                continue;
            if (!spell.IsPercent || GoesWithHit(spell) || !IsAttack(spell.Sort) || Random.Shared.Next(100) >= PassiveOdds(client, spell))
                continue;
            return await AttackAsync(client, spell, targetID, x, y, now, passive: true, swing: true);
        }
        return false;
    }

    // Weapon skills that go with a hit rather than in place of a swing, at their percent: a
    // stun for the power's milliseconds (magictype's status 16; Earthquake's description:
    // the target can't attack), or poison (status 2)
    private const int StunStatus = 16, PoisonStatus = 2;

    private static bool GoesWithHit(MagicType spell) =>
        spell.Sort == MagicSort.AttackStatus && spell.Status is StunStatus or PoisonStatus;

    // After the caster's swing or shot hurt the target
    public static async Task AfterHitAsync(Client client, uint targetID, DateTime now)
    {
        foreach (var (type, learned) in client.Skills.AllSpells())
            if (Kernel.Magics.TryGet(type, learned.Level, out var spell) && spell.IsPassive && GoesWithHit(spell) &&
                spell.WeaponSubtype != 0 && Holds(client, spell.WeaponSubtype) && Random.Shared.Next(100) < spell.Percent)
                await AfflictAsync(client, spell, targetID, now);
    }

    private static async Task AfflictAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var character = client.Character;
        Monster monster = null;
        Client player = null;
        ushort x = 0, y = 0;
        bool found = Attacks.IsMonster(targetID)
            ? Kernel.Monsters.TryGet(character.MapID, out var map) && map.TryGet(targetID, out monster, out x, out y) && monster.Alive
            : Kernel.Players.TryGet(targetID, out player) && player.Map == client.Map && player.Map.TryGetPosition(player, out x, out y);
        if (!found)
            return;

        var effect = new MsgMagicEffect(client.ID, x, y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((targetID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        if (spell.Status == PoisonStatus)
        {
            var poison = Poison.From(spell, now);
            if (player != null)
                Kernel.Post(player, () => Poison.StartAsync(player, poison, DateTime.UtcNow));
            else
                await Poison.StartAsync(monster, poison);
        }
        else
        {
            var until = now + TimeSpan.FromMilliseconds(Math.Max(0, spell.Power));
            if (player != null)
                Kernel.Post(player, () => StunAsync(player, until));
            else if (monster.Stun(until))
                foreach (var other in Monsters.PlayersInView(monster))
                    await other.SendAsync(new MsgUserAttrib(monster.Identity, AttributeType.Status, monster.Status(now)));
        }
        LogCast(client, spell, x, y, 1);
    }

    // On the player's queue
    private static async Task StunAsync(Client target, DateTime until)
    {
        if (target.Character == null || target.Life.Dead)
            return;
        Attacks.Stop(target);
        target.Effects.Set(StatusFlags.Stun, until, DateTime.UtcNow);
        await Pking.SendStatusAsync(target);
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} got status 0x{Status:X} for {Seconds}s from a stun",
            target.Character.Name, StatusFlags.Stun, (int)(until - DateTime.UtcNow).TotalSeconds);
    }

    private static bool IsBossOrGuard(Client client, uint targetID) =>
        Attacks.IsMonster(targetID) && Kernel.Monsters.TryGet(client.Character.MapID, out var map) &&
        map.TryGet(targetID, out var monster, out _, out _) && (monster.Type.Boss || monster.IsGuard);

    // Gaping Wounds goes off twice as often with its weapons in both hands, as its
    // description says
    private static uint PassiveOdds(Client client, MagicType spell) =>
        spell.Sort == MagicSort.DecLife && BothHandsHold(client, spell.WeaponSubtype) ? spell.Percent * 2 : spell.Percent;

    private static bool BothHandsHold(Client client, uint weaponSubtype) =>
        new[] { ItemPosition.RightHand, ItemPosition.LeftHand }
            .Select(p => client.Equipment?[p])
            .All(item => item != null && WeaponsOf(weaponSubtype).Contains(Proficiency.WeaponType(item.TypeID)));

    // The client's description: Triple Attack's percent against monsters, a third of it
    // against players
    private static int TripleAttackOdds(Client client, uint targetID) => AgainstPlayer(client, targetID) ? 300 : 100;

    private static bool AgainstPlayer(Client client, uint targetID) =>
        !Attacks.IsMonster(targetID) &&
        Training.TrainingGround.FindGoal(client, targetID) == null &&
        Social.GuildWar.FindTarget(client, targetID) == null;

    // Windstorm: at its percent, a third against players, a rapier swing is a combo of three
    // hits of a swing each, shown as the skill
    private const int WindstormHits = 3, WindstormAgainstPlayersPercent = 33;

    private static async Task<bool> TryWindstormAsync(Client client, uint targetID, ushort x, ushort y, DateTime now)
    {
        if (!Pirates.TryGetLearned(client, Pirates.Windstorm, out var spell) ||
            spell.WeaponSubtype != 0 && !Holds(client, spell.WeaponSubtype) ||
            Random.Shared.Next(100) >= (AgainstPlayer(client, targetID) ? WindstormAgainstPlayersPercent : spell.Percent))
            return false;
        // The swing checked the reach; each hit of the combo shows on its own, as Triple
        // Attack's do
        var combo = spell with
        {
            Sort = MagicSort.Attack,
            Power = MagicType.PercentBase + 100,
            Distance = ushort.MaxValue,
        };
        return await AttackAsync(client, combo, targetID, x, y, now, passive: true, hits: WindstormHits, swing: true);
    }

}
