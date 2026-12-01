namespace Fetih.Game.Magic;

using Fetih.Game.Combat;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

public static partial class Casting
{
    // Heals the caster if the target isn't a living player in reach; a spell for many
    // (Healing Rain) heals the caster and the living teammates in reach too
    private static async Task HealAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var target = Friendly(client, spell, targetID);
        var targets = new List<Client> { target };
        if (spell.Multi)
            targets = targets.Append(client).Concat(Teammates(client, spell.Distance)).Distinct().ToList();
        await PayAsync(client, spell, now);
        var character = target.Character;
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        foreach (var healed in targets)
            effect.Targets.Add((healed.ID, HealOf(spell, healed)));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        foreach (var healed in targets)
        {
            uint amount = HealOf(spell, healed);
            Kernel.Post(healed, () => HealAsync(healed, amount));
        }
        LogCast(client, spell, character.X, character.Y, targets.Count);
        await GainExperienceAsync(client, spell, HealOf(spell, target));
    }

    // A negative power (Restore's -32768) heals to full
    private static uint HealOf(MagicType spell, Client target) =>
        spell.Power >= 0 ? (uint)spell.Power
            : (uint)Math.Max(0, Attributes.MaxHealth(target) - (target.Character?.HealthPoints ?? 0));

    private static async Task HealAsync(Client target, uint amount)
    {
        var healed = target.Character;
        if (healed == null || target.Life.Dead)
            return;
        healed.HealthPoints = (ushort)Math.Min(Attributes.MaxHealth(target), healed.HealthPoints + amount);
        var health = new MsgUserAttrib(target.ID, AttributeType.Health, healed.HealthPoints);
        await target.SendAsync(health);
        await Movement.SendToViewAsync(target, health);
    }

    // Living teammates on the caster's map within the distance
    private static IEnumerable<Client> Teammates(Client client, uint distance)
    {
        var character = client.Character;
        foreach (var member in Social.Teams.OthersOf(client))
        {
            var other = member.Character;
            if (other != null && !member.Life.Dead && member.Map == client.Map &&
                MonsterAI.Distance(character.X, character.Y, other.X, other.Y) <= distance + DistanceSlack)
                yield return member;
        }
    }

    // Revive and Pray raise a dead player where they lie
    private static async Task ReviveAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var character = client.Character;
        Client target = null;
        string reason =
            targetID == client.ID || !Kernel.Players.TryGet(targetID, out target) || target.Character == null ||
            target.Map != client.Map ? "not_found" :
            !target.Life.Dead ? "alive_target" :
            Buffs.Shackled(target.Effects, now) ? "shackled" :
            MonsterAI.Distance(character.X, character.Y, target.Character.X, target.Character.Y) >
                spell.Distance + DistanceSlack ? "too_far" :
            null;
        if (reason != null)
        {
            Reject(client, spell.Type, reason);
            return;
        }

        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, target.Character.X, target.Character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        Kernel.Post(target, () => Death.ReviveHereAsync(target, $"magic {spell.Type} from {character.Name}"));
        Social.CaptureTheFlag.OnHelp(client, target, Social.CaptureTheFlag.ReviveExploits, "revive");
        await Tournaments.GuildPk.OnReviveAsync(client, target);
        LogCast(client, spell, target.Character.X, target.Character.Y, 1);
    }

    // Toxic Fog poisons the monsters and attackable players around the cell aimed at, each
    // at the spell's percent
    private static async Task FogAsync(Client client, MagicType spell, ushort x, ushort y, DateTime now)
    {
        var character = client.Character;
        if (MonsterAI.Distance(character.X, character.Y, x, y) > spell.Distance + DistanceSlack)
        {
            Reject(client, spell.Type, "too_far");
            return;
        }

        var victims = Around(client, now)
            .Where(v => MonsterAI.Distance(x, y, v.X, v.Y) <= spell.Range)
            .Take(MaxTargets)
            .ToList();
        // Bosses and guards shrug the fog off
        foreach (var victim in victims)
            victim.Missed = victim.Monster is { } monster && (monster.Type.Boss || monster.IsGuard) ||
                Random.Shared.Next(100) >= spell.Percent;
        await PayAsync(client, spell, now);
        // Damage 1 marks a target the fog poisoned, 0 one it missed
        var effect = new MsgMagicEffect(client.ID, x, y, spell.Type) { MagicLevel = spell.Level };
        foreach (var victim in victims)
            effect.Targets.Add((victim.ID, victim.Missed ? 0u : 1u));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);

        int poisoned = 0;
        foreach (var victim in victims)
        {
            if (victim.Player != null)
                await Pking.OnAttackAsync(client, victim.Player);
            else if (victim.Monster.IsGuard)
                await Pking.FlashAsync(client, Pking.FlashTime, "attack_guard");
            else
                victim.Monster.Provoke(client.ID);
            if (victim.Missed)
                continue;
            poisoned++;
            var poison = Poison.From(spell, now);
            if (victim.Player != null)
            {
                var target = victim.Player;
                Kernel.Post(target, () => Poison.StartAsync(target, poison, DateTime.UtcNow));
            }
            else
                await Poison.StartAsync(victim.Monster, poison);
        }
        LogCast(client, spell, x, y, poisoned);
    }

    // Kraken's Revenge puts Black Spot on the target and the nearest around it
    private static async Task KrakenAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var (target, reason) = FindTarget(client, spell, targetID, now);
        if (target == null)
        {
            Reject(client, spell.Type, reason);
            return;
        }

        var victims = Around(client, now)
            .Where(v => v.ID != target.ID && MonsterAI.Distance(target.X, target.Y, v.X, v.Y) <= spell.Range)
            .OrderBy(v => MonsterAI.Distance(target.X, target.Y, v.X, v.Y))
            .Prepend(target)
            .Take(KrakenTargets[Math.Min(spell.Level, KrakenTargets.Length - 1)])
            .ToList();
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, target.X, target.Y, spell.Type) { MagicLevel = spell.Level };
        foreach (var victim in victims)
            effect.Targets.Add((victim.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);

        var until = now + TimeSpan.FromSeconds(spell.StepSeconds);
        foreach (var victim in victims)
        {
            if (victim.Player != null)
                await Pking.OnAttackAsync(client, victim.Player);
            else if (victim.Monster?.IsGuard == true)
                await Pking.FlashAsync(client, Pking.FlashTime, "attack_guard");
            else
                victim.Monster?.Provoke(client.ID);
            var expires = Pirates.Spot(victim.ID, until);
            Pirates.ScheduleClear(client, victim.ID, expires, now);
        }
        LogCast(client, spell, target.X, target.Y, victims.Count);
    }

    // Archer Bane takes a player's status (Fly) away, at the spell's percent
    private static async Task TakeStatusAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        ulong flag = Buffs.FlagOf(spell.Status);
        var (victim, reason) = flag == 0 ? (null, "unknown_status") : FindTarget(client, spell, targetID, now);
        if (victim != null && victim.Player == null)
            (victim, reason) = (null, "not_player");
        if (victim == null)
        {
            Reject(client, spell.Type, reason);
            return;
        }

        var target = victim.Player;
        bool taken = target.Effects.Has(flag, now) && Random.Shared.Next(100) < spell.Percent;
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, victim.X, victim.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Pking.OnAttackAsync(client, target);
        if (taken)
            Kernel.Post(target, async () =>
            {
                target.Effects.Remove(flag);
                await Pking.SendStatusAsync(target);
                LogEvents.For(typeof(Casting), LogEvents.StatusEnded).Information(
                    "{Name} lost status 0x{Status:X} to {Caster}'s {MagicName}",
                    target.Character?.Name, flag, client.Character.Name, spell.Name);
            });
        LogCast(client, spell, victim.X, victim.Y, 1);
    }

    // Meditation turns the caster's stamina into mana, the spell's power of it
    private static async Task MeditateAsync(Client client, MagicType spell, DateTime now)
    {
        var character = client.Character;
        ushort mana = (ushort)Math.Min(Attributes.MaxMana(client), character.ManaPoints + Math.Max(0, spell.Power));
        uint restored = (uint)(mana - character.ManaPoints);
        if (restored == 0)
        {
            Reject(client, spell.Type, "full_mana");
            return;
        }

        await PayAsync(client, spell, now);
        character.ManaPoints = mana;
        await client.SendAsync(new MsgUserAttrib(client.ID, AttributeType.Mana, character.ManaPoints));
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((client.ID, restored));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        LogCast(client, spell, character.X, character.Y, 1);
        await GainExperienceAsync(client, spell, restored);
    }

    // Roar fills the XP bars of the caster's teammates in view
    private static async Task RoarAsync(Client client, MagicType spell, DateTime now)
    {
        var character = client.Character;
        var members = Social.Teams.OthersOf(client)
            .Where(m => m.Character != null && !m.Life.Dead && m.Map == client.Map &&
                GameMap<Client>.InView(character.X, character.Y, m.Character.X, m.Character.Y))
            .ToList();
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        foreach (var member in members)
            effect.Targets.Add((member.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        foreach (var member in members)
            Kernel.Post(member, () => member.Character == null || member.Life.Dead || !Recovery.HasXpSkill(member)
                ? Task.CompletedTask
                : Recovery.AddXpAsync(member, Energy.MaxXp, DateTime.UtcNow));
        LogCast(client, spell, character.X, character.Y, members.Count);
    }

    private static async Task AttachAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var status = Buffs.StatusOf(spell.Type);
        if (status == UInt128.Zero)
        {
            Reject(client, spell.Type, "unknown_status");
            return;
        }

        var target = spell.IsXpSkill || spell.OnSelf || spell.Sort == MagicSort.ShieldBlock ? client : Friendly(client, spell, targetID);
        // Defensive Stance cancels when cast again while active
        if (status == StatusFlags.DefensiveStance && target.Effects.Remove(status))
        {
            await Pking.SendStatusAsync(target);
            LogEvents.For(typeof(Casting), LogEvents.StatusEnded).Information(
                "{Name} ended {MagicName}", target.Character.Name, spell.Name);
            return;
        }
        await PayAsync(client, spell, now);
        if (status == StatusFlags.Superman || status == StatusFlags.Cyclone || status == StatusFlags.Oblivion)
            target.Energy.KoCount = 0;
        var (seconds, power) = status == StatusFlags.AzureShield ? AzureShieldOf(spell) : (spell.StepSeconds, spell.Power);
        target.Effects.Set(status, now + TimeSpan.FromSeconds(seconds), now, power);
        if (status == StatusFlags.Stigma || status == StatusFlags.Accuracy || status == StatusFlags.Shield ||
            status == StatusFlags.AzureShield)
            Social.CaptureTheFlag.OnHelp(client, target, Social.CaptureTheFlag.HelpExploits, "buff");

        var character = target.Character;
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Pking.SendStatusAsync(target);
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} got status 0x{Status:X} for {Seconds}s from {Caster}'s {MagicName}",
            character.Name, status, seconds, client.Character.Name, spell.Name);
        LogCast(client, spell, character.X, character.Y, 1);
    }

    // Azure Shield's seconds and the damage it takes, by level, as its descriptions have
    // them; magictype gives it neither
    private static readonly (uint Seconds, int Absorbs)[] AzureShieldLevels =
        { (30, 1200), (35, 2800), (40, 5200), (50, 8000), (60, 12000) };

    private static (uint Seconds, int Absorbs) AzureShieldOf(MagicType spell) =>
        AzureShieldLevels[Math.Min(spell.Level, AzureShieldLevels.Length - 1)];

    // A monk keeps one aura up on themself and the teammates within its range, as long as
    // magictype's step; casting it again takes it down, casting another swaps it. A
    // teammate who comes in range later asks for it.
    private static async Task AuraAsync(Client client, MagicType spell, DateTime now)
    {
        var flag = Buffs.AuraOf(spell.Type);
        if (flag == UInt128.Zero)
        {
            Reject(client, spell.Type, "unknown_status");
            return;
        }
        var character = client.Character;
        bool off = client.Aura == spell.Type;
        await DropAuraAsync(client);
        if (off)
        {
            LogCast(client, spell, character.X, character.Y, 0);
            return;
        }

        var members = Teammates(client, spell.Range).Prepend(client).ToList();
        await PayAsync(client, spell, now);
        client.Aura = spell.Type;
        client.AuraLevel = spell.Level;
        // The client turns the caster toward the first target, and keeps their facing when
        // there's none, so the monk isn't listed
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        foreach (var member in members)
        {
            member.Effects.Set(flag, now + TimeSpan.FromSeconds(spell.StepSeconds), now, spell.Power);
            if (member != client)
                effect.Targets.Add((member.ID, 0));
        }
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        var aura = AuraOf(client, spell);
        foreach (var member in Social.Teams.OthersOf(client).Prepend(client))
            await member.SendAsync(aura.With(MsgAura.AuraAction.Add));
        foreach (var member in members)
        {
            await member.SendAsync(aura.With(MsgAura.AuraAction.Got));
            await Pking.SendStatusAsync(member);
        }
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} put up {MagicName} on {Count} players", character.Name, spell.Name, members.Count);
        LogCast(client, spell, character.X, character.Y, members.Count);
    }

    private static MsgAura AuraOf(Client owner, MagicType spell) => new MsgAura
    {
        OwnerID = owner.ID,
        Aura = AuraTypeOf(spell.Type),
        Level = spell.Level,
        Range = spell.Range,
        Power = (uint)Math.Max(0, spell.Power),
    };

    private static MsgAura.AuraType AuraTypeOf(ushort magicType) => magicType switch
    {
        10395 => MsgAura.AuraType.Tyrant,
        10410 => MsgAura.AuraType.Fend,
        10420 => MsgAura.AuraType.Metal,
        10421 => MsgAura.AuraType.Wood,
        10422 => MsgAura.AuraType.Water,
        10423 => MsgAura.AuraType.Fire,
        10424 => MsgAura.AuraType.Earth,
        _ => MsgAura.AuraType.None,
    };

    // On the asker's queue: the owner's aura goes to them if it's up, they're the owner
    // or a teammate, and they're within its range
    public static async Task AskForAuraAsync(Client client, uint ownerID, MsgAura.AuraType type)
    {
        var character = client.Character;
        var now = DateTime.UtcNow;
        Client owner = null;
        MagicType spell = null;
        string reason =
            character == null || client.Life.Dead ? "dead" :
            !Kernel.Players.TryGet(ownerID, out owner) || owner.Character == null || owner.Map != client.Map ? "not_found" :
            owner.Aura == 0 || AuraTypeOf(owner.Aura) != type ||
                !Kernel.Magics.TryGet(owner.Aura, owner.AuraLevel, out spell) ? "no_aura" :
            owner != client && !Social.Teams.OthersOf(owner).Contains(client) ? "not_teammate" :
            MonsterAI.Distance(owner.Character.X, owner.Character.Y, character.X, character.Y) >
                spell.Range + DistanceSlack ? "too_far" :
            null;
        if (reason != null)
        {
            LogEvents.For(typeof(Casting), LogEvents.CombatRejected).Debug(
                "{Name} can't have aura {Aura} of {OwnerId}: {Reason}", character?.Name, type, ownerID, reason);
            return;
        }
        var flag = Buffs.AuraOf(spell.Type);
        if (!client.Effects.Has(flag, now))
        {
            client.Effects.Set(flag, now + TimeSpan.FromSeconds(spell.StepSeconds), now, spell.Power);
            await Pking.SendStatusAsync(client);
        }
        await client.SendAsync(AuraOf(owner, spell).With(MsgAura.AuraAction.Got));
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} came into {Owner}'s {MagicName}", character.Name, owner.Character.Name, spell.Name);
    }

    // Takes the monk's aura off them and their teammates
    public static async Task DropAuraAsync(Client client)
    {
        var flag = Buffs.AuraOf(client.Aura);
        Kernel.Magics.TryGet(client.Aura, client.AuraLevel, out var spell);
        client.Aura = 0;
        if (flag == UInt128.Zero)
            return;
        var aura = spell != null ? AuraOf(client, spell) : null;
        foreach (var member in Social.Teams.OthersOf(client).Prepend(client))
        {
            if (member.Effects.Remove(flag))
            {
                await Pking.SendStatusAsync(member);
                if (aura != null)
                    await member.SendAsync(aura.With(MsgAura.AuraAction.Lost));
            }
            if (aura != null)
                await member.SendAsync(aura.With(MsgAura.AuraAction.Remove));
        }
        LogEvents.For(typeof(Casting), LogEvents.StatusEnded).Information(
            "{Name} took down aura 0x{Status:X}", client.Character?.Name, flag);
    }

    // Soul Shackle keeps a dead player from reviving for magictype's step. As the client
    // describes it: sure against a lower battle power, 5% less for each point above the
    // caster's.
    private static async Task ShackleAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var character = client.Character;
        Client target = null;
        string reason =
            !Kernel.Players.TryGet(targetID, out target) || target == client || target.Character == null ||
            target.Map != client.Map ? "not_found" :
            !target.Life.Dead ? "alive_target" :
            Buffs.Shackled(target.Effects, now) ? "shackled" :
            !Pking.CanAttack(client, target) ? "pk_mode" :
            MonsterAI.Distance(character.X, character.Y, target.Character.X, target.Character.Y) >
                spell.Distance + DistanceSlack ? "too_far" :
            null;
        if (reason != null)
        {
            Reject(client, spell.Type, reason);
            return;
        }

        int above = (int)Attributes.BattlePower(target.Character) - (int)Attributes.BattlePower(character);
        bool shackled = Random.Shared.Next(100) < 100 - 5 * Math.Max(0, above);
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, target.Character.X, target.Character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Pking.OnAttackAsync(client, target);
        if (shackled)
        {
            target.Effects.Set(StatusFlags.SoulShackle, now + TimeSpan.FromSeconds(spell.StepSeconds), now);
            Social.CaptureTheFlag.OnShackle(client, target);
            await Pking.SendStatusAsync(target);
            LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
                "{Name} got status 0x{Status:X} for {Seconds}s from {Caster}'s {MagicName}",
                target.Character.Name, StatusFlags.SoulShackle, spell.StepSeconds, character.Name, spell.Name);
        }
        LogCast(client, spell, target.Character.X, target.Character.Y, shackled ? 1 : 0);
        await GainExperienceAsync(client, spell, shackled ? 1u : 0u);
    }

    // Poison Star keeps a player from potions for magictype's step, at its percent: less
    // against a higher battle power, as the client describes it, 5% less for each point
    private static async Task PoisonStarAsync(Client client, MagicType spell, uint targetID, DateTime now)
    {
        var (victim, reason) = FindTarget(client, spell, targetID, now);
        if (victim != null && victim.Player == null)
            (victim, reason) = (null, "not_player");
        if (victim == null)
        {
            Reject(client, spell.Type, reason);
            return;
        }

        var target = victim.Player;
        int above = (int)Attributes.BattlePower(target.Character) - (int)Attributes.BattlePower(client.Character);
        bool hit = Random.Shared.Next(100) < (int)spell.Percent - 5 * Math.Max(0, above);
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, victim.X, victim.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Pking.OnAttackAsync(client, target);
        if (hit)
            Kernel.Post(target, async () =>
            {
                var at = DateTime.UtcNow;
                if (target.Character == null || target.Life.Dead)
                    return;
                target.Effects.Set(StatusFlags.NoPotion, at + TimeSpan.FromSeconds(spell.StepSeconds), at);
                await Pking.SendStatusAsync(target);
                LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
                    "{Name} got status 0x{Status:X} for {Seconds}s from {Caster}'s {MagicName}",
                    target.Character.Name, StatusFlags.NoPotion, spell.StepSeconds, client.Character.Name, spell.Name);
            });
        LogCast(client, spell, victim.X, victim.Y, hit ? 1 : 0);
        await GainExperienceAsync(client, spell, hit ? 1u : 0u);
    }

    private static async Task TransformAsync(Client client, MagicType spell, DateTime now)
    {
        if (!Transforming.TryGetType(spell, out var type))
        {
            Reject(client, spell.Type, "unknown_monster");
            return;
        }
        var character = client.Character;
        await PayAsync(client, spell, now);
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((client.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Transforming.StartAsync(client, type, spell.StepSeconds, now);
        LogCast(client, spell, character.X, character.Y, 1);
    }

    private static async Task SwitchCounterKillAsync(Client client, MagicType spell, DateTime now)
    {
        var character = client.Character;
        await PayAsync(client, spell, now);
        client.CounterKill = !client.CounterKill;
        await client.SendAsync(new MsgInteract(MsgInteract.InteractionType.CounterKillSwitch, client.ID, client.ID,
            character.X, character.Y, client.CounterKill ? 1u : 0u));
        LogEvents.For(typeof(Casting), client.CounterKill ? LogEvents.StatusStarted : LogEvents.StatusEnded).Information(
            "{Name} switched {MagicName} {State}", character.Name, spell.Name, client.CounterKill ? "on" : "off");
        LogCast(client, spell, character.X, character.Y, 0);
    }

    // Takes poison and Soul Shackle away; Compassion leaves the shackle
    private static async Task DispelAsync(Client client, MagicType spell, List<Client> targets, DateTime now)
    {
        var character = client.Character;
        await PayAsync(client, spell, now);
        if (client.NextCastAt < now + DispelInterval)
            client.NextCastAt = now + DispelInterval;
        var at = targets[0].Character;
        var effect = new MsgMagicEffect(client.ID, at.X, at.Y, spell.Type) { MagicLevel = spell.Level };
        foreach (var target in targets)
            effect.Targets.Add((target.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);

        var flags = spell.Sort == MagicSort.Compassion
            ? (UInt128)(StatusFlags.Poisoned | StatusFlags.ToxicFog)
            : StatusFlags.Poisoned | StatusFlags.ToxicFog | StatusFlags.SoulShackle;
        foreach (var target in targets)
            Kernel.Post(target, async () =>
            {
                var had = target.Effects.Status(DateTime.UtcNow) & flags;
                if (had == UInt128.Zero)
                    return;
                target.Effects.Remove(StatusFlags.Poisoned);
                target.Effects.Remove(StatusFlags.ToxicFog);
                target.Poison = null;
                if ((flags & StatusFlags.SoulShackle) != UInt128.Zero && target.Effects.Remove(StatusFlags.SoulShackle))
                    Social.CaptureTheFlag.OnHelp(client, target, Social.CaptureTheFlag.HelpExploits, "unshackle");
                await Pking.SendStatusAsync(target);
                LogEvents.For(typeof(Casting), LogEvents.StatusEnded).Information(
                    "{Name} lost status 0x{Status:X} to {Caster}'s {MagicName}",
                    target.Character?.Name, had, character.Name, spell.Name);
            });
        LogCast(client, spell, at.X, at.Y, targets.Count);
    }

    // A player in reach, living or dead, or the caster
    private static Client Anyone(Client client, MagicType spell, uint targetID)
    {
        if (targetID == 0 || targetID == client.ID || !Kernel.Players.TryGet(targetID, out var target) ||
            target.Character == null || target.Map != client.Map ||
            MonsterAI.Distance(client.Character.X, client.Character.Y, target.Character.X, target.Character.Y) >
                spell.Distance + DistanceSlack)
            return client;
        return target;
    }

    private static async Task RideAsync(Client client, MagicType spell, DateTime now)
    {
        await PayAsync(client, spell, now);
        var character = client.Character;
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((client.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Riding.MountAsync(client);
        LogCast(client, spell, character.X, character.Y, 1);
    }

    private static Client Friendly(Client client, MagicType spell, uint targetID)
    {
        if (targetID == 0 || targetID == client.ID || !Kernel.Players.TryGet(targetID, out var target) ||
            target.Character == null || target.Life.Dead || target.Map != client.Map ||
            MonsterAI.Distance(client.Character.X, client.Character.Y, target.Character.X, target.Character.Y) >
                spell.Distance + DistanceSlack)
            return client;
        return target;
    }

}
