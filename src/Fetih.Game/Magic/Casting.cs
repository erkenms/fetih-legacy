namespace Fetih.Game.Magic;

using Fetih.Game.Combat;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

// Spells, cast with MsgInteract 24 on the caster's queue. Spells that hurt (attack, bomb,
// line, fan) hit monsters and the players the caster's PK mode allows; heals and status
// spells go to a player in view or the caster. Damage to a player is applied on their
// queue, as for melee.
public static partial class Casting
{
    private const int DistanceSlack = 1;

    // As many targets as one MsgMagicEffect shows
    private const int MaxTargets = 28;

    // Half-angle in degrees (120° total); bow fans widen 3° per level (165°..180°)
    private const double FanHalfAngle = 60;
    private const double BowFanBaseHalfAngle = 82.5;

    public static TimeSpan MinimumDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    private static readonly HashSet<MagicSort> Supported = new HashSet<MagicSort> {
        MagicSort.Attack, MagicSort.Bomb, MagicSort.Line, MagicSort.Fan,
        MagicSort.Recruit, MagicSort.AttachStatus, MagicSort.Riding, MagicSort.AttackStatus,
        MagicSort.DetachStatus, MagicSort.AddMana, MagicSort.DispatchXp, MagicSort.DecLife,
        MagicSort.GroundSting, MagicSort.RadiantPalm, MagicSort.WhirlwindKick, MagicSort.TripleAttack,
        MagicSort.Aura, MagicSort.ShieldBlock, MagicSort.Serenity, MagicSort.Tranquility, MagicSort.Compassion,
        MagicSort.Oblivion, MagicSort.ScurvyBomb, MagicSort.GaleBomb, MagicSort.BladeTempest,
        MagicSort.KrakensRevenge, MagicSort.CannonBarrage, MagicSort.BlackbeardsRage,
        MagicSort.ShurikenVortex, MagicSort.CounterKill, MagicSort.Collide,
        MagicSort.Transform, MagicSort.StarArrow, MagicSort.DragonWhirl,
        MagicSort.ChargingVortex, MagicSort.MortalDrag,
    };

    public const ushort FatalStrike = 6011;

    // Serenity, Tranquility and Compassion, as the client describes them
    public static readonly TimeSpan DispelInterval = TimeSpan.FromSeconds(3);

    // Scurvy Bomb's fatigue: how much more stamina each of its levels makes spells cost,
    // as its description in MagicEffect.ini has it
    private static readonly int[] FatigueStamina = { 5, 6, 6, 8, 8 };

    // As many as Gale Bomb's description says it hits, and Kraken's Revenge at each level
    private const int GaleBombTargets = 3;
    private static readonly int[] KrakenTargets = { 3, 3, 4, 4, 5 };

    // What Cannon Barrage and Blackbeard's Rage do to players, by percent of the attack, as
    // their descriptions have it; magictype's power is for monsters
    private const int CannonAgainstPlayers = 10;
    private static readonly int[] BlackbeardAgainstPlayers = { 20, 22, 24, 27, 30 };

    // A monster, a player or a training ground goal
    private sealed record Victim(Monster Monster, Client Player, Npc Goal, ushort X, ushort Y)
    {
        public uint Damage { get; set; }
        public List<uint> Hits { get; } = new List<uint>();
        public bool Missed { get; set; }
        public uint ID => this.Monster?.Identity ?? this.Goal?.NpcID ?? this.Player.ID;
    }

    public static async Task CastAsync(Client client, ushort magicType, uint targetID, ushort x, ushort y)
    {
        var character = client.Character;
        var now = DateTime.UtcNow;
        SkillLevel learned = null;
        MagicType spell = null;
        string reason =
            character == null ? "no_character" :
            client.Life.Dead ? "dead" :
            !client.Skills.TryGetSpell(magicType, out learned) ? "not_learned" :
            !Kernel.Magics.TryGet(magicType, learned.Level, out spell) ? "unknown_magic" :
            null;
        // Getting off costs nothing
        if (reason == null && spell.Sort == MagicSort.Riding && client.Mount.Riding)
        {
            await Riding.DismountAsync(client, "magic");
            return;
        }
        reason ??= Problem(client, spell, now);
        if (reason != null)
        {
            Reject(client, magicType, reason);
            return;
        }
        // The client lets a spell be cast in the air and casts it once it lands
        if (now < client.LandsAt)
        {
            Later(client, client.LandsAt - now, () => CastAsync(client, magicType, targetID, x, y));
            return;
        }

        Attacks.Stop(client);
        ActivityTracker.Attack(client);
        if (spell.Sort is not (MagicSort.Riding or MagicSort.ChargingVortex))
            await Riding.DismountToFightAsync(client, "magic");
        switch (spell.Sort)
        {
            case MagicSort.Riding:
                await RideAsync(client, spell, now);
                break;
            case MagicSort.Recruit:
                await HealAsync(client, spell, targetID, now);
                break;
            case MagicSort.AttachStatus when spell.Type == FatalStrike:
                await StartXpStatusAsync(client, spell, now);
                break;
            case MagicSort.AttachStatus when Buffs.StatusOf(spell.Type) == StatusFlags.NoPotion:
                await PoisonStarAsync(client, spell, targetID, now);
                break;
            case MagicSort.AttachStatus when Buffs.StatusOf(spell.Type) == StatusFlags.SoulShackle:
                await ShackleAsync(client, spell, targetID, now);
                break;
            case MagicSort.AttachStatus:
            case MagicSort.ShieldBlock:
            case MagicSort.Oblivion:
                await AttachAsync(client, spell, targetID, now);
                break;
            case MagicSort.DetachStatus when spell.Status > 0:
                await TakeStatusAsync(client, spell, targetID, now);
                break;
            case MagicSort.DetachStatus:
                await ReviveAsync(client, spell, targetID, now);
                break;
            case MagicSort.AddMana:
                await MeditateAsync(client, spell, now);
                break;
            case MagicSort.DispatchXp:
                await RoarAsync(client, spell, now);
                break;
            case MagicSort.GroundSting:
                await FogAsync(client, spell, x, y, now);
                break;
            case MagicSort.Aura:
                await AuraAsync(client, spell, now);
                break;
            case MagicSort.Serenity:
                await DispelAsync(client, spell, new List<Client> { client }, now);
                break;
            case MagicSort.Tranquility:
                await DispelAsync(client, spell, new List<Client> { Anyone(client, spell, targetID) }, now);
                break;
            case MagicSort.Compassion:
                await DispelAsync(client, spell, Teammates(client, spell.Range).Prepend(client).ToList(), now);
                break;
            case MagicSort.Transform:
                await TransformAsync(client, spell, now);
                break;
            case MagicSort.CounterKill:
                await SwitchCounterKillAsync(client, spell, now);
                break;
            case MagicSort.KrakensRevenge:
                await KrakenAsync(client, spell, targetID, now);
                break;
            case MagicSort.ShurikenVortex:
            case MagicSort.CannonBarrage or MagicSort.BlackbeardsRage when !InXpStatus(client, spell, now):
                await StartXpStatusAsync(client, spell, now);
                break;
            default:
                await AttackAsync(client, spell, targetID, x, y, now);
                break;
        }
    }

    private static string Problem(Client client, MagicType spell, DateTime now) =>
        !Supported.Contains(spell.Sort) ? "unsupported_sort" :
        spell.IsPassive ? "passive" :
        now < client.NextCastAt ? "too_soon" :
        client.Effects.Has(StatusFlags.Stun, now) ? "stunned" :
        spell.IsXpSkill && ServerDriven(spell) && InXpStatus(client, spell, now) ? "xp_status" :
        spell.IsXpSkill && !client.Effects.Has(StatusFlags.XpFull, now) && !InXpStatus(client, spell, now) ? "xp_not_full" :
        client.Character.ManaPoints < spell.UseMana && !Training.TrainingGround.CostsNothing(client) ? "no_mana" :
        client.Energy.Stamina < StaminaOf(client, spell, now) ? "no_stamina" :
        spell.WeaponSubtype != 0 && !Holds(client, spell.WeaponSubtype) ? "wrong_weapon" :
        spell.UseItem != 0 && ItemToUse(client, spell) == null ? "no_item" :
        spell.Sort == MagicSort.Riding ? Riding.Problem(client) :
        spell.Sort == MagicSort.ChargingVortex && !client.Mount.Riding ? "not_mounted" :
        XpStatusOf(spell) is var xp && (xp == StatusFlags.ShurikenVortex || xp == StatusFlags.FatalStrike) &&
            Buffs.Flying(client.Effects, now) ? "flying" :
        Buffs.StatusOf(spell.Type) == StatusFlags.Fly &&
            (client.Effects.Has(StatusFlags.ShurikenVortex, now) || client.Effects.Has(StatusFlags.FatalStrike, now)) ? "xp_status" :
        null;

    // 5619 Conquer.exe (VA 0x6dcd20) only checks amount > 0; accepting a partial last quiver
    // lets Quivers.UseAsync clear slot 5, which triggers CHero::AutoEquipArrow (VA 0x6d36cf).
    public static Database.Models.DbItem ItemToUse(Equipment equipment, MagicType spell)
    {
        var item = equipment?[ItemPosition.LeftHand];
        return item != null && item.TypeID / 1000 % 1000 == spell.UseItem && item.Amount > 0
            ? item : null;
    }

    private static Database.Models.DbItem ItemToUse(Client client, MagicType spell) =>
        ItemToUse(client.Equipment, spell);

    // Magictype uses 50000 for any non-bow two-handed weapon (Charging Vortex)
    public static bool Holds(Client client, uint weaponSubtype) =>
        new[] { ItemPosition.RightHand, ItemPosition.LeftHand }
            .Select(p => client.Equipment?[p])
            .Any(item => item != null && (weaponSubtype == 50000
                ? ItemSlots.IsTwoHanded(item.TypeID) && !ItemSlots.IsBow(item.TypeID)
                : WeaponsOf(weaponSubtype).Contains(Proficiency.WeaponType(item.TypeID))));

    private static IEnumerable<uint> WeaponsOf(uint weaponSubtype)
    {
        for (; weaponSubtype > 0; weaponSubtype /= 1000)
            yield return weaponSubtype % 1000;
    }


    private static bool IsAttack(MagicSort sort) => sort is MagicSort.Attack or MagicSort.AttackStatus or MagicSort.DecLife or
        MagicSort.Bomb or MagicSort.Line or MagicSort.Fan or MagicSort.RadiantPalm or MagicSort.WhirlwindKick or
        MagicSort.BladeTempest or MagicSort.ScurvyBomb or MagicSort.GaleBomb or MagicSort.CannonBarrage or
        MagicSort.ChargingVortex or MagicSort.MortalDrag;

    // Spells that hit around the cell aimed at, within their distance of the caster
    private static bool AtCell(MagicType spell) =>
        spell.Sort is MagicSort.ScurvyBomb or MagicSort.GaleBomb or MagicSort.CannonBarrage ||
        spell.Sort == MagicSort.Bomb && (spell.Target & 4) != 0;

    // Ninja XP skills the client casts once: the server spins Shuriken Vortex every step, and
    // turns each melee click into a Fatal Strike
    private static bool ServerDriven(MagicType spell) =>
        spell.Sort == MagicSort.ShurikenVortex || spell.Type == FatalStrike;

    // The status of an XP skill whose first cast only starts it: while it's on, the pirates'
    // client casts the skill for each attack
    private static UInt128 XpStatusOf(MagicType spell) => spell.Sort switch
    {
        MagicSort.CannonBarrage => StatusFlags.CannonBarrage,
        MagicSort.BlackbeardsRage => StatusFlags.BlackbeardsRage,
        MagicSort.ShurikenVortex => StatusFlags.ShurikenVortex,
        _ when spell.Type == FatalStrike => StatusFlags.FatalStrike,
        _ => 0,
    };

    // Shuriken Vortex goes off every step, active times over
    private static uint XpStatusSeconds(MagicType spell) =>
        spell.Sort == MagicSort.ShurikenVortex ? spell.StepSeconds * Math.Max(1, spell.ActiveTimes) : spell.StepSeconds;

    private static bool InXpStatus(Client client, MagicType spell, DateTime now) =>
        XpStatusOf(spell) is var flag && flag != 0 && client.Effects.Has(flag, now);

    // A spell that costs stamina costs more during Scurvy Bomb's fatigue, and none on the
    // training ground
    private static byte StaminaOf(Client client, MagicType spell, DateTime now) =>
        spell.UseStamina == 0 || Training.TrainingGround.CostsNothing(client) ? (byte)0 :
        (byte)Math.Min(byte.MaxValue, spell.UseStamina + (client.Effects.Power(StatusFlags.Fatigue, now) ?? 0));


    // A passive skill costs nothing and doesn't delay the next cast
    private static async Task PayAsync(Client client, MagicType spell, DateTime now, bool passive = false)
    {
        if (passive)
            return;
        var character = client.Character;
        client.NextCastAt = now + TimeSpan.FromMilliseconds(Math.Max(MinimumDelay.TotalMilliseconds, spell.DelayMilliseconds));
        bool free = Training.TrainingGround.CostsNothing(client);
        if (spell.UseMana > 0 && !free)
        {
            character.ManaPoints -= spell.UseMana;
            await client.SendAsync(new MsgUserAttrib(client.ID, AttributeType.Mana, character.ManaPoints));
        }
        await Recovery.UseStaminaAsync(client, StaminaOf(client, spell, now));
        if (spell.UseItem != 0 && !free && ItemToUse(client, spell) is Database.Models.DbItem item)
            await Quivers.UseAsync(client, item, spell.UseItemCount);
        if (spell.IsXpSkill && !InXpStatus(client, spell, now))
        {
            client.Effects.Remove(StatusFlags.XpFull);
            await Recovery.SetXpAsync(client, 0);
            await Pking.SendStatusAsync(client);
        }
    }


    private static void LogCast(Client client, MagicType spell, int x, int y, int targets) =>
        LogEvents.For(typeof(Casting), LogEvents.MagicCast).Debug(
            "{Name} cast {MagicName} {MagicType} level {Level} at {X},{Y} on {TargetCount} targets",
            client.Character.Name, spell.Name, spell.Type, spell.Level, x, y, targets);

    private static void Reject(Client client, ushort magicType, string reason) =>
        LogEvents.For(typeof(Casting), LogEvents.MagicRejected).Warning(
            "{Name} can't cast {MagicType}: {Reason}", client.Character?.Name, magicType, reason);
}
