namespace Fetih.Game.Magic;

using Fetih.Game.Combat;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

public static partial class Casting
{
    // A swing (a weapon skill going off in place of one) hits stakes, a spell scarecrows
    private static async Task<bool> AttackAsync(Client client, MagicType spell, uint targetID, ushort x, ushort y,
        DateTime now, bool passive = false, int hits = 1, bool swing = false)
    {
        IEnumerable<Victim> Around(Client client, DateTime now) => Casting.Around(client, now, goals: true, swing);
        (Victim, string) FindTarget(Client client, MagicType spell, uint targetID, DateTime now) =>
            Casting.FindTarget(client, spell, targetID, now, swing);
        var character = client.Character;
        List<Victim> victims;
        (ushort X, ushort Y)? dashTo = null;
        byte direction = 0;
        (ushort X, ushort Y)? knockTo = null;
        if (spell.Sort == MagicSort.Collide)
        {
            // Dash: a step toward the cell aimed at (or facing if aimed at self); who stands
            // there is hit and knocked a cell on, and the caster takes their cell, unless they can't go
            direction = x == character.X && y == character.Y
                ? (byte)(character.Direction % 8)
                : Movement.DirectionTo(character.X, character.Y, x, y, character.Direction);
            int toX = character.X + Movement.DeltaX[direction], toY = character.Y + Movement.DeltaY[direction];
            victims = Around(client, now).Where(v => v.X == toX && v.Y == toY).Take(1).ToList();
            int backX = toX + Movement.DeltaX[direction], backY = toY + Movement.DeltaY[direction];
            bool canStep = Movement.CheckDash(client, toX, toY) == null;
            bool canKnock = victims.Count > 0 && victims[0].Goal == null && Movement.CheckDash(client, backX, backY) == null &&
                !Around(client, now).Any(v => v.X == backX && v.Y == backY);
            if (!canStep && victims.Count == 0)
            {
                Reject(client, spell.Type, "blocked_cell");
                return false;
            }
            if (canStep && (victims.Count == 0 || canKnock))
                dashTo = ((ushort)toX, (ushort)toY);
            if (canKnock)
                knockTo = ((ushort)backX, (ushort)backY);
            (x, y) = ((ushort)toX, (ushort)toY);
        }
        else if (spell.Sort == MagicSort.BlackbeardsRage)
        {
            // The target and the nearest around it, as many as the spell's active times
            var (target, reason) = FindTarget(client, spell, targetID, now);
            if (target == null)
            {
                Reject(client, spell.Type, reason);
                return false;
            }
            victims = Around(client, now)
                .Where(v => v.ID != target.ID && MonsterAI.Distance(target.X, target.Y, v.X, v.Y) <= spell.Range)
                .OrderBy(v => MonsterAI.Distance(target.X, target.Y, v.X, v.Y))
                .Prepend(target)
                .Take((int)Math.Max(1, spell.ActiveTimes))
                .ToList();
            (x, y) = (target.X, target.Y);
        }
        else if (spell.Sort == MagicSort.StarArrow)
        {
            // The arrow throws the target back along the line from the archer, as far as the
            // spell's range from the archer and the way is clear
            var (victim, reason) = FindTarget(client, spell, targetID, now);
            if (victim == null)
            {
                Reject(client, spell.Type, reason);
                return false;
            }
            victims = new List<Victim> { victim };
            (x, y) = (victim.X, victim.Y);
            direction = Movement.DirectionTo(character.X, character.Y, x, y, character.Direction);
            foreach (var cell in victim.Goal == null ? KnockedBack(client, victim, (int)spell.Range) : Enumerable.Empty<(ushort, ushort)>())
                knockTo = cell;
            if (knockTo is var (landX, landY))
                (x, y) = (landX, landY);
        }
        else if (spell.Sort is MagicSort.DragonWhirl or MagicSort.ChargingVortex)
        {
            // The caster leaps toward the cell aimed at, as far as the way is clear, and hits
            // all within the range of where they land
            if (MonsterAI.Distance(character.X, character.Y, x, y) > spell.Distance + DistanceSlack)
            {
                Reject(client, spell.Type, "too_far");
                return false;
            }
            var (aimX, aimY) = (x, y);
            (x, y) = (character.X, character.Y);
            foreach (var cell in Line(character.X, character.Y, aimX, aimY))
            {
                if (Movement.CheckDash(client, cell.X, cell.Y) != null)
                    break;
                (x, y) = cell;
            }
            if (x != character.X || y != character.Y)
                dashTo = (x, y);
            ushort landX = x, landY = y;
            victims = Around(client, now)
                .Where(v => MonsterAI.Distance(landX, landY, v.X, v.Y) <= spell.Range)
                .OrderBy(v => MonsterAI.Distance(landX, landY, v.X, v.Y))
                .Take(MaxTargets)
                .ToList();
        }
        else if (spell.Sort == MagicSort.MortalDrag)
        {
            // Hook a target and swing them behind the caster along the line through the caster
            var (victim, reason) = FindTarget(client, spell, targetID, now);
            if (victim == null)
            {
                Reject(client, spell.Type, reason);
                return false;
            }
            if (victim.Monster is { } boss && boss.Type.Boss)
            {
                Reject(client, spell.Type, "boss");
                return false;
            }
            victims = new List<Victim> { victim };
            // Keep MsgMagicEffect at the victim's current cell so CMagicEffectHook doesn't
            // snap-teleport in 50 ms (TraceEffectSpeed=50); Drag() arcs them smoothly via Jump
            (x, y) = (victim.X, victim.Y);
            direction = Movement.DirectionTo(victim.X, victim.Y, character.X, character.Y, character.Direction);
            if (victim.Goal == null && !ResistsDrag(client, victim))
            {
                foreach (var cell in DraggedBehind(client, victim, (int)spell.Distance))
                    knockTo = cell;
            }
        }
        else if (spell.Sort is MagicSort.Attack or MagicSort.AttackStatus or MagicSort.DecLife or MagicSort.TripleAttack)
        {
            var (victim, reason) = FindTarget(client, spell, targetID, now);
            if (victim == null)
            {
                Reject(client, spell.Type, reason);
                return false;
            }
            victims = new List<Victim> { victim };
            (x, y) = (victim.X, victim.Y);
        }
        else if (AtCell(spell))
        {
            if (MonsterAI.Distance(character.X, character.Y, x, y) > spell.Distance + DistanceSlack)
            {
                Reject(client, spell.Type, "too_far");
                return false;
            }
            victims = Around(client, now)
                .Where(v => MonsterAI.Distance(x, y, v.X, v.Y) <= spell.Range)
                .OrderBy(v => MonsterAI.Distance(x, y, v.X, v.Y))
                .Take(spell.Sort == MagicSort.GaleBomb ? GaleBombTargets : MaxTargets)
                .ToList();
        }
        else if (spell.Sort == MagicSort.BladeTempest)
        {
            // The client sends the cell it dashes to, no farther than the distance
            string reason = MonsterAI.Distance(character.X, character.Y, x, y) > spell.Distance + DistanceSlack
                ? "too_far" : Movement.CheckDash(client, x, y);
            if (reason != null)
            {
                Reject(client, spell.Type, reason);
                return false;
            }
            var path = Line(character.X, character.Y, x, y).ToHashSet();
            path.Add((character.X, character.Y));
            victims = Around(client, now).Where(v => path.Contains((v.X, v.Y))).Take(MaxTargets).ToList();
        }
        else
        {
            if (spell.Sort == MagicSort.ShurikenVortex)
                (x, y) = (character.X, character.Y);
            // The client aims at where it shows the target, which can be a step behind a
            // monster on the move, so a spell cast on a target in reach always hits it
            Victim clicked = null;
            if (targetID != 0 && spell.Sort is MagicSort.Line or MagicSort.RadiantPalm or MagicSort.Fan &&
                FindTarget(client, spell, targetID, now).Item1 is { } found)
            {
                clicked = found;
                if (found.X != character.X || found.Y != character.Y)
                    (x, y) = (found.X, found.Y);
            }
            // If aimed at the caster's own cell (e.g. a target sharing the tile), cast along
            // the caster's facing direction instead of rejecting
            if (spell.Sort is MagicSort.Line or MagicSort.RadiantPalm or MagicSort.Fan &&
                x == character.X && y == character.Y)
            {
                byte facing = (byte)(character.Direction % 8);
                x = (ushort)Math.Clamp(character.X + Movement.DeltaX[facing], 0, ushort.MaxValue);
                y = (ushort)Math.Clamp(character.Y + Movement.DeltaY[facing], 0, ushort.MaxValue);
            }
            victims = Around(client, now)
                .Where(v => InShape(spell, character.X, character.Y, x, y, v.X, v.Y))
                .Take(MaxTargets)
                .ToList();
            if (clicked != null && victims.All(v => v.ID != clicked.ID))
                victims.Insert(0, clicked);
            // The client lets a body that's still falling be clicked; only reject if nothing living is in range
            if (victims.Count == 0 && AimsAtDead(client, targetID))
            {
                Reject(client, spell.Type, "dead_target");
                return false;
            }
        }

        var stats = Stats.Of(client);
        foreach (var victim in victims)
        {
            victim.Missed = victim.Player != null && Resists(client, victim.Player, spell);
            for (int hit = 0; hit < hits; hit++)
            {
                uint damage = victim.Missed ? 0 :
                    victim.Monster != null ? AgainstMonster(client, stats, spell, victim.Monster, now) :
                    victim.Goal != null ? AgainstGoal(client, stats, spell, victim.Goal, now) :
                    AgainstPlayer(client, stats, spell, victim.Player, now);
                victim.Hits.Add(damage);
                victim.Damage += damage;
                // A combo ends with the hit that kills
                if (victim.Monster != null && victim.Damage >= victim.Monster.Health)
                    break;
            }
        }

        await PayAsync(client, spell, now, passive);
        if (client.Effects.Remove(StatusFlags.Invisible))
            await Pking.SendStatusAsync(client);
        await Durability.WearOnAttackAsync(client);
        var effect = new MsgMagicEffect(client.ID, x, y, spell.Type) { MagicLevel = spell.Level };
        // The client plays a kick that lifts its targets (Whirlwind Kick) as X hits, each
        // showing a share of the damage and lifting the targets higher, up to 99
        if (Kernel.MagicEffects.Find(spell.Type, spell.Level)?.Represent == MagicEffect.Lift)
            (effect.X, effect.Y) = (LiftHits, 0);
        // Gale Bomb (SortOfAct 60) throws each target up to 6 tiles away from the bomb center
        // using the target entry's +0x14/+0x18 coordinates (0,0 would throw them off-map).
        const int GaleBombPush = 6;
        var galeKnocks = new Dictionary<uint, (ushort X, ushort Y, byte Dir)>();
        if (spell.Sort == MagicSort.GaleBomb)
        {
            var taken = Around(client, now).Select(v => (v.X, v.Y)).ToHashSet();
            foreach (var victim in victims)
            {
                if (victim.Missed || victim.Goal != null ||
                    victim.Monster is { } m && (m.Type.Boss || m.IsGuard))
                {
                    galeKnocks[victim.ID] = (victim.X, victim.Y, character.Direction);
                    continue;
                }
                int fromX = victim.X == x && victim.Y == y ? character.X : x;
                int fromY = victim.X == x && victim.Y == y ? character.Y : y;
                var landed = (victim.X, victim.Y);
                foreach (var cell in PushedAway(client, fromX, fromY, victim.X, victim.Y, GaleBombPush, taken))
                    landed = cell;
                taken.Remove((victim.X, victim.Y));
                taken.Add(landed);
                galeKnocks[victim.ID] = (landed.X, landed.Y,
                    Movement.DirectionTo(fromX, fromY, landed.X, landed.Y, character.Direction));
            }
        }

        foreach (var victim in victims)
            foreach (var damage in victim.Hits)
                if (galeKnocks.TryGetValue(victim.ID, out var gk))
                    effect.Targets.Add(new MsgMagicEffect.TargetEntry(victim.ID, damage, gk.X, gk.Y));
                else
                    effect.Targets.Add((victim.ID, damage));
        // Dash shows as MsgInteract 27, which the client takes as a move to its cell, with the
        // direction in the data's high byte and the damage below
        Network.Packets.IPacket shown = spell.Sort != MagicSort.Collide ? effect : new MsgInteract(
            MsgInteract.InteractionType.Dash, client.ID, victims.FirstOrDefault()?.ID ?? 0,
            dashTo?.X ?? character.X, dashTo?.Y ?? character.Y,
            (uint)direction << 24 | Math.Min(victims.FirstOrDefault()?.Damage ?? 0, 0xFFFFFFu));
        if (spell.Sort == MagicSort.BladeTempest)
            await Movement.DashAsync(client, x, y, effect);
        else if (dashTo is var (toX, toY))
            await Movement.DashAsync(client, toX, toY, shown);
        else
        {
            // The client turns the caster toward the first target and keeps their facing
            // when there's none, so a swing at nothing (a target out of reach) turns first
            if (victims.Count == 0 && spell.Sort is MagicSort.Line or MagicSort.RadiantPalm or MagicSort.Fan)
            {
                character.Direction = Movement.DirectionTo(character.X, character.Y, x, y, character.Direction);
                var turn = MsgAction.Turn(client.ID, character.Direction);
                await client.SendAsync(turn);
                await Movement.SendToViewAsync(client, turn);
            }
            await client.SendAsync(shown);
            await Movement.SendToViewAsync(client, shown);
        }
        if (knockTo is var (knockX, knockY))
        {
            if (spell.Sort == MagicSort.MortalDrag)
                Drag(victims[0], knockX, knockY, direction, now);
            else
                Knock(victims[0], knockX, knockY, direction);
        }
        foreach (var victim in victims)
            if (galeKnocks.TryGetValue(victim.ID, out var gk) && (gk.X != victim.X || gk.Y != victim.Y))
                Push(victim, gk.X, gk.Y, gk.Dir, now);
        // A kick's targets can't move while it holds them in the air, as its description says
        if (Kernel.MagicEffects.Find(spell.Type, spell.Level) is { Represent: MagicEffect.Lift, LastTime: > 0 } lift)
            Hold(victims, now + TimeSpan.FromMilliseconds(lift.LastTime));

        // Blade Tempest spots all it hits, once Black Spot is learned
        MagicType blackSpot = null;
        bool spots = spell.Sort == MagicSort.BladeTempest &&
            Pirates.TryGetLearned(client, Pirates.BlackSpot, out blackSpot);
        foreach (var victim in victims.Where(v => v.Damage > 0))
        {
            if (spots)
                await Pirates.SpotAsync(client, blackSpot, victim.ID, victim.X, victim.Y, now);
            else
                await Pirates.AfterDamageAsync(client, victim.ID, victim.X, victim.Y, now);
        }
        if (spell.Sort == MagicSort.BladeTempest ||
            spell.Type == Pirates.EagleEye && victims.Any(v => Pirates.IsSpotted(v.ID, now)))
            await Pirates.RushAsync(client, spell.Sort == MagicSort.BladeTempest ? "blade_tempest" : "black_spot");

        uint experience = 0;
        var show = Kernel.MagicEffects.Find(spell.Type, spell.Level);
        for (int i = 0; i < victims.Count; i++)
        {
            var victim = victims[i];
            var after = HitShownAfter(show, spell, character.X, character.Y, x, y, victim) + ShotGap(spell) * i;
            if (victim.Player != null)
            {
                var target = victim.Player;
                await Pking.OnAttackAsync(client, target);
                Later(target, after, () => Attacks.DamagePlayerAsync(client, target, victim.Damage, "magic"));
                if (spell.Sort == MagicSort.ScurvyBomb && !victim.Missed)
                    Later(target, after, () => FatigueAsync(client, target, spell));
                continue;
            }
            if (victim.Goal != null)
            {
                if (victim.Goal.IsGuildWarTarget)
                    await Social.GuildWar.AfterHitAsync(client, victim.Goal, victim.Damage, "magic");
                else
                    await Training.TrainingGround.AfterHitAsync(client, victim.Goal, victim.Damage, "magic");
                continue;
            }

            var monster = victim.Monster;
            if (monster.IsGuard)
                await Pking.FlashAsync(client, Pking.FlashTime, "attack_guard");
            if (victim.Damage == 0)
                monster.Provoke(client.ID);
            var (dealt, killed) = victim.Damage > 0 ? monster.Damage(victim.Damage, client.ID, now) : (0u, false);
            if (victim.Damage > 0 && dealt == 0 && !killed)
                continue;
            if (!monster.IsGuard)
                experience += dealt;
            var (mx, my) = galeKnocks.TryGetValue(victim.ID, out var gk) ? (gk.X, gk.Y)
                : knockTo is var (kx, ky) ? (kx, ky) : (victim.X, victim.Y);
            if (killed && after > TimeSpan.Zero)
                Later(client, after, () => client.Character == null ? Task.CompletedTask
                    : Attacks.AfterMonsterHitAsync(client, monster, mx, my, dealt, killed));
            else
                await Attacks.AfterMonsterHitAsync(client, monster, mx, my, dealt, killed);
        }

        LogCast(client, spell, x, y, victims.Count);
        await GainExperienceAsync(client, spell, experience);
        return true;
    }

    // Blackbeard's Rage shoots its targets one after another, so each falls a shot after the
    // one before rather than all at once
    public static TimeSpan BlackbeardShotGap { get; set; } = TimeSpan.FromMilliseconds(330);

    private static TimeSpan ShotGap(MagicType spell) =>
        spell.Sort == MagicSort.BlackbeardsRage ? BlackbeardShotGap : TimeSpan.Zero;

    // When the client shows a victim's last hit, so what it kills falls then rather than
    // before: the client lets a monster fall a moment after the Kill, and a hit shown later
    // stands it up again at no life. CMagicEffectBase::GetWoundDelayOfTarget waits
    // DelayOfTarget3DEffect + WoundDelayOfTarget (not IntoneDuration). A thrown body (the
    // bombs) adds TraceEffectDelay + TraceEffectSpeed * worldDistance; Gale Bomb has
    // SortOfAct 60 so the client wounds immediately, but we still wait for its bomb to land.
    // A shot covers (TraceEffectSpeed + TraceEffectAcceleration * t) * t world units in t
    // seconds; arrow skills (96/97) wait 800 ms (+ 150 ms per extra arrow for 96) and fly at
    // 1600 world units/s; a combo's hits come ExtraCmdTime apart.
    // Minimum wait after MsgMagicEffect before Kill/damage so the client processes at least
    // one frame of CMagicEffectBase::ProcessTargetWound (which calls SetCommand and clears
    // any pending die timer 0x33 if it runs after MsgInteract Kill arrives).
    public const int HitFrameMarginMs = 100;

    private const int MultiArrowStepMs = 150;

    private static TimeSpan HitShownAfter(MagicEffect effect, MagicType spell, ushort casterX, ushort casterY,
        ushort aimX, ushort aimY, Victim victim) =>
        HitShownAfter(effect, spell, casterX, casterY, aimX, aimY, victim.X, victim.Y, victim.Hits.Count);

    public static TimeSpan HitShownAfter(MagicEffect effect, MagicType spell, ushort casterX, ushort casterY,
        ushort aimX, ushort aimY, ushort victimX, ushort victimY, int hitCount = 1)
    {
        if (effect == null)
            return TimeSpan.FromMilliseconds(HitFrameMarginMs);
        // A kick that lifts its targets (Whirlwind Kick) is told of a kill at once: when the
        // kick ends, the client lands the living and lets the dead fall
        if (effect.Represent == MagicEffect.Lift)
            return TimeSpan.Zero;
        double ms = effect.TargetDelay + effect.WoundDelay;
        if (effect.Represent == MagicEffect.Thrown && effect.Traces)
            ms += effect.TraceDelay + effect.TraceSpeed * (int)Movement.WorldDistance(casterX, casterY, aimX, aimY);
        // Blackbeard's Rage keeps its shots a measured gap apart
        else if (effect.Represent is MagicEffect.Shot or MagicEffect.ShotEx or MagicEffect.ShotChain or MagicEffect.BumpArrow &&
            effect.Traces && spell.Sort != MagicSort.BlackbeardsRage)
            ms = Math.Max(ms, ShotFlight(Movement.WorldDistance(casterX, casterY, victimX, victimY),
                effect.TraceSpeed, effect.TraceAcceleration));
        else if (effect.Represent == MagicEffect.ArrowFan)
            ms = Math.Max(ms, Attacks.ArrowFlightMs(casterX, casterY, victimX, victimY));
        else if (effect.Represent == MagicEffect.MultiArrow)
            ms = Math.Max(ms, Attacks.ArrowFlightMs(casterX, casterY, victimX, victimY,
                (spell.Level + 1) * MultiArrowStepMs));
        else if (effect.Represent == MagicEffect.Combo)
            ms = Math.Max(ms, effect.HitGap * Math.Max(0, hitCount - 1));
        if (spell.Sort == MagicSort.CannonBarrage)
            ms += CannonBarrageLanding;
        else if (spell.Sort == MagicSort.GaleBomb)
            // SortOfAct 60 wounds immediately on the client, so subtract the client's 200 ms die timer
            ms = Math.Max(0, ms - 200);
        else if (spell.Sort == MagicSort.MortalDrag)
            ms = Math.Max(ms, 450);
        return TimeSpan.FromMilliseconds(ms + HitFrameMarginMs);
    }

    // The client shows Cannon Barrage's hits at once, but its shells fall about this long
    // after, as seen in the client
    private const int CannonBarrageLanding = 600;

    // Milliseconds for (speed + acceleration * t) * t to reach the distance
    private static double ShotFlight(double distance, int speed, int acceleration)
    {
        if (distance <= 0)
            return 0;
        if (acceleration == 0)
            return speed > 0 ? distance / speed * 1000 : 0;
        return (-speed + Math.Sqrt((double)speed * speed + 4.0 * acceleration * distance)) / (2.0 * acceleration) * 1000;
    }

    // Runs the work on the player's queue after the delay, or now
    private static void Later(Client client, TimeSpan delay, Func<Task> work)
    {
        if (delay <= TimeSpan.Zero)
            Kernel.Post(client, work);
        else
            _ = Task.Delay(delay).ContinueWith(_ => Kernel.Post(client, work), TaskScheduler.Default);
    }

    private static async Task StartXpStatusAsync(Client client, MagicType spell, DateTime now)
    {
        var character = client.Character;
        var flag = XpStatusOf(spell);
        await PayAsync(client, spell, now);
        client.Effects.Set(flag, now + TimeSpan.FromSeconds(XpStatusSeconds(spell)), now, spell.Power);
        if (spell.Sort == MagicSort.ShurikenVortex)
            client.NextVortexAt = now + VortexStep(spell);
        var effect = new MsgMagicEffect(client.ID, character.X, character.Y, spell.Type) { MagicLevel = spell.Level };
        effect.Targets.Add((client.ID, 0));
        await client.SendAsync(effect);
        await Movement.SendToViewAsync(client, effect);
        await Pking.SendStatusAsync(client);
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} got status 0x{Status:X} for {Seconds}s from {Caster}'s {MagicName}",
            character.Name, flag, XpStatusSeconds(spell), character.Name, spell.Name);
        LogCast(client, spell, character.X, character.Y, 1);
    }

    // Fatal Strike's spell while its status is on and its weapon in hand, or null
    public static MagicType FatalStrikeOf(Client client, DateTime now) =>
        client.Effects.Has(StatusFlags.FatalStrike, now) && Pirates.TryGetLearned(client, FatalStrike, out var spell) &&
        (spell.WeaponSubtype == 0 || Holds(client, spell.WeaponSubtype)) ? spell : null;

    public const ushort ShurikenVortex = 6010;

    private static TimeSpan VortexStep(MagicType spell) => TimeSpan.FromSeconds(Math.Max(1, spell.StepSeconds));

    // On the player's queue, from Recovery's tick: while Shuriken Vortex is on, it hits
    // around the ninja every step, wherever they've walked
    public static async Task VortexTickAsync(Client client, DateTime now)
    {
        var character = client.Character;
        if (character == null || client.Life.Dead || !client.Effects.Has(StatusFlags.ShurikenVortex, now) ||
            now < client.NextVortexAt || !Pirates.TryGetLearned(client, ShurikenVortex, out var spell))
            return;
        client.NextVortexAt = now + VortexStep(spell);
        await AttackAsync(client, spell, 0, character.X, character.Y, now, passive: true);
    }

    private static (Victim Victim, string Reason) FindTarget(Client client, MagicType spell, uint targetID, DateTime now,
        bool swing = false)
    {
        var character = client.Character;
        Victim victim = null;
        string reason;
        if (Training.TrainingGround.FindGoal(client, targetID) is Npc goal)
        {
            reason = Training.TrainingGround.Problem(client, goal, spell: !swing);
            if (reason == null)
                victim = new Victim(null, null, goal, goal.X, goal.Y);
        }
        else if (Social.GuildWar.FindTarget(client, targetID) is Npc gwTarget)
        {
            reason = Social.GuildWar.Problem(client, gwTarget);
            if (reason == null)
                victim = new Victim(null, null, gwTarget, gwTarget.X, gwTarget.Y);
        }
        else if (Attacks.IsMonster(targetID))
        {
            Monster monster = null;
            ushort mx = 0, my = 0;
            reason =
                !Kernel.Monsters.TryGet(character.MapID, out var map) ||
                !map.TryGet(targetID, out monster, out mx, out my) ? "not_found" :
                !monster.Alive ? "dead_target" :
                monster.IsGuard && client.Pk.Mode != PkMode.Free ? "guard_not_free_pk" :
                null;
            if (reason == null)
                victim = new Victim(monster, null, null, mx, my);
        }
        else
        {
            Client target = null;
            ushort px = 0, py = 0;
            reason =
                !Kernel.Players.TryGet(targetID, out target) || target.Character == null ||
                target.Map != client.Map || !target.Map.TryGetPosition(target, out px, out py) ? "not_found" :
                target.Life.Dead ? "dead_target" :
                now < target.Life.ProtectedUntil ? "protected" :
                Pking.IsPeaceful(character.MapID) ? "peaceful_map" :
                !Pking.CanAttack(client, target) ? "pk_mode" :
                null;
            if (reason == null)
                victim = new Victim(null, target, null, px, py);
        }

        if (victim != null &&
            MonsterAI.Distance(character.X, character.Y, victim.X, victim.Y) > spell.Distance + DistanceSlack)
            return (null, "too_far");
        return (victim, reason);
    }

    // Arcs a dragged target smoothly to (x, y) via MsgAction Jump after a brief hook beat
    private static void Drag(Victim victim, ushort x, ushort y, byte direction, DateTime now)
    {
        if (victim.Player is Client player)
            _ = Task.Delay(100).ContinueWith(_ => Kernel.Post(player, () =>
                player.Life.Dead ? Task.CompletedTask : Movement.DragAsync(player, x, y, direction)),
                TaskScheduler.Default);
        else
            _ = Task.Delay(100).ContinueWith(_ => MonsterAI.Post(async () =>
            {
                var monster = victim.Monster;
                var until = now + TimeSpan.FromMilliseconds(900);
                if (monster.NextMoveAt < until)
                    monster.NextMoveAt = until;
                await Monsters.JumpAsync(monster, x, y);
            }), TaskScheduler.Default);
    }

    // Moves a living target to (x, y) silently for clients already in view (Mortal Drag /
    // Gale Bomb, where MsgMagicEffect already animates the move), pausing monster AI briefly
    // so it doesn't immediately walk back and interrupt the animation
    private static void Push(Victim victim, ushort x, ushort y, byte direction, DateTime now)
    {
        if (victim.Player is Client player)
            Kernel.Post(player, () => player.Life.Dead ? Task.CompletedTask : Movement.PushAsync(player, x, y));
        else
            MonsterAI.Post(async () =>
            {
                var monster = victim.Monster;
                if (!monster.Alive)
                    return;
                var until = now + TimeSpan.FromMilliseconds(800);
                if (monster.NextMoveAt < until)
                    monster.NextMoveAt = until;
                await Monsters.PushAsync(monster, x, y, direction);
            });
    }

    // Moves a living target to (x, y): a player at once, a monster a step at a time
    private static void Knock(Victim victim, ushort x, ushort y, byte direction)
    {
        if (victim.Player is Client player)
            Kernel.Post(player, () => player.Life.Dead ? Task.CompletedTask : Movement.PushAsync(player, x, y));
        else
            MonsterAI.Post(async () =>
            {
                var monster = victim.Monster;
                while (monster.Alive && (monster.X != x || monster.Y != y) &&
                    await Monsters.StepAsync(monster, Movement.DirectionTo(monster.X, monster.Y, x, y, direction), run: false))
                {
                }
            });
    }

    private static bool AimsAtDead(Client client, uint targetID) =>
        Attacks.IsMonster(targetID) && Kernel.Monsters.TryGet(client.Character.MapID, out var map) &&
        map.TryGet(targetID, out var monster, out _, out _) && !monster.Alive;

    private const ushort LiftHits = 6;

    private static void Hold(List<Victim> victims, DateTime until)
    {
        var monsters = victims.Where(v => v.Monster != null).Select(v => v.Monster).ToList();
        if (monsters.Count > 0)
            MonsterAI.Post(() =>
            {
                foreach (var monster in monsters)
                    if (monster.NextMoveAt < until)
                        monster.NextMoveAt = until;
                return Task.CompletedTask;
            });
    }

    // The cells past the victim on the line from the caster, up to range cells from the
    // caster, until one is blocked or taken
    private static IEnumerable<(ushort X, ushort Y)> KnockedBack(Client client, Victim victim, int range)
    {
        var character = client.Character;
        int dx = victim.X - character.X, dy = victim.Y - character.Y;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0 || steps >= range)
            yield break;
        var taken = Around(client, DateTime.UtcNow).Where(v => v.ID != victim.ID).Select(v => (v.X, v.Y)).ToHashSet();
        int endX = character.X + dx * range / steps, endY = character.Y + dy * range / steps;
        foreach (var cell in Line(character.X, character.Y, endX, endY).Skip(steps))
        {
            if (Movement.CheckDash(client, cell.X, cell.Y) != null || taken.Contains(cell))
                yield break;
            yield return cell;
        }
    }

    // Guards only in free PK mode, so an area spell doesn't make the caster flash by accident.
    // Training ground goals for attacks: stakes for a swing, scarecrows for a spell.
    private static IEnumerable<Victim> Around(Client client, DateTime now, bool goals = false, bool swing = false)
    {
        var character = client.Character;
        if (goals)
        {
            foreach (var goal in Training.TrainingGround.InView(client, spell: !swing))
                yield return new Victim(null, null, goal, goal.X, goal.Y);
            foreach (var gwTarget in Social.GuildWar.InView(client))
                yield return new Victim(null, null, gwTarget, gwTarget.X, gwTarget.Y);
        }
        if (Kernel.Monsters != null && Kernel.Monsters.TryGet(character.MapID, out var monsters))
            foreach (var monster in monsters.InView(character.X, character.Y))
                if (monster.Alive && (!monster.IsGuard || client.Pk.Mode == PkMode.Free) &&
                    monsters.TryGetPosition(monster, out var mx, out var my))
                    yield return new Victim(monster, null, null, mx, my);

        foreach (var player in client.Map.InView(character.X, character.Y, except: client))
            if (player.Character != null && !player.Life.Dead && now >= player.Life.ProtectedUntil &&
                Pking.CanAttack(client, player) && client.Map.TryGetPosition(player, out var px, out var py))
                yield return new Victim(null, player, null, px, py);
    }

    // The cells from the one after (x, y) to (toX, toY)
    private static IEnumerable<(ushort X, ushort Y)> Line(int x, int y, int toX, int toY)
    {
        int dx = toX - x, dy = toY - y;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        for (int i = 1; i <= steps; i++)
            yield return ((ushort)(x + (int)Math.Round((double)dx * i / steps)),
                (ushort)(y + (int)Math.Round((double)dy * i / steps)));
    }

    // The cells behind the caster on the line from the victim through the caster, up to range
    // cells from the caster, until one is blocked or taken (Mortal Drag)
    private static IEnumerable<(ushort X, ushort Y)> DraggedBehind(Client client, Victim victim, int range)
    {
        var character = client.Character;
        int dx = character.X - victim.X, dy = character.Y - victim.Y;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0)
        {
            byte back = (byte)((character.Direction + 4) % 8);
            dx = Movement.DeltaX[back];
            dy = Movement.DeltaY[back];
            steps = 1;
        }
        var taken = Around(client, DateTime.UtcNow).Where(v => v.ID != victim.ID).Select(v => (v.X, v.Y)).ToHashSet();
        int endX = character.X + dx * range / steps, endY = character.Y + dy * range / steps;
        foreach (var cell in Line(character.X, character.Y, endX, endY))
        {
            if (Movement.CheckDash(client, cell.X, cell.Y) != null || taken.Contains(cell))
                yield break;
            yield return cell;
        }
    }

    // Mortal Drag's description: sure against equal/lower BP, -5% per BP above (min 5%)
    private static bool ResistsDrag(Client caster, Victim victim)
    {
        if (victim.Player is not { } target)
            return false;
        int gap = (int)Attributes.BattlePower(target.Character) - (int)Attributes.BattlePower(caster.Character);
        if (gap <= 0)
            return false;
        int hitChance = Math.Max(5, 100 - gap * 5);
        return Random.Shared.Next(100) >= hitChance;
    }

    // Pushes a victim up to push cells away from (fromX, fromY) until blocked or taken
    private static IEnumerable<(ushort X, ushort Y)> PushedAway(Client client, int fromX, int fromY,
        ushort vx, ushort vy, int push, HashSet<(ushort X, ushort Y)> taken)
    {
        int dx = vx - fromX, dy = vy - fromY;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0)
        {
            byte dir = (byte)(client.Character.Direction % 8);
            dx = Movement.DeltaX[dir];
            dy = Movement.DeltaY[dir];
            steps = 1;
        }
        int endX = vx + dx * push / steps, endY = vy + dy * push / steps;
        foreach (var cell in Line(vx, vy, endX, endY))
        {
            if (Movement.CheckDash(client, cell.X, cell.Y) != null || taken.Contains(cell))
                yield break;
            yield return cell;
        }
    }

    public static bool InShape(MagicType spell, int x, int y, int aimX, int aimY, int tx, int ty)
    {
        int range = (int)(spell.Sort == MagicSort.Fan && spell.WeaponSubtype == 500 ? spell.Distance : spell.Range);
        if (MonsterAI.Distance(x, y, tx, ty) > range)
            return false;
        // A target sharing the caster's own cell is always inside the caster's AoE/directional shape
        if (tx == x && ty == y)
            return spell.Sort is MagicSort.Bomb or MagicSort.WhirlwindKick or MagicSort.ShurikenVortex or
                MagicSort.Line or MagicSort.RadiantPalm or MagicSort.Fan;
        switch (spell.Sort)
        {
            case MagicSort.Bomb:
            case MagicSort.WhirlwindKick:
            case MagicSort.ShurikenVortex:
                return true;
            case MagicSort.Line:
                return OnLine(x, y, aimX, aimY, tx, ty, range);
            // Broad 3-tile-wide wave along the 4-tile line to match Radiant Palm's wide animation
            case MagicSort.RadiantPalm:
                return OnBroadLine(x, y, aimX, aimY, tx, ty, (int)spell.Distance);
            case MagicSort.Fan:
                {
                    if (aimX == x && aimY == y)
                        return false;
                    double aim = Math.Atan2(aimY - y, aimX - x);
                    double target = Math.Atan2(ty - y, tx - x);
                    double degrees = Math.Abs(Math.IEEERemainder(target - aim, 2 * Math.PI)) * 180 / Math.PI;
                    double halfAngle = spell.WeaponSubtype == 500
                        ? Math.Min(90, BowFanBaseHalfAngle + spell.Level * 1.5)
                        : FanHalfAngle;
                    return degrees <= halfAngle;
                }
            default:
                return false;
        }
    }

    private static bool OnBroadLine(int x, int y, int aimX, int aimY, int tx, int ty, int length)
    {
        if (MonsterAI.Distance(x, y, tx, ty) > length)
            return false;
        int dx = aimX - x, dy = aimY - y;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0)
            return false;
        for (int i = 1; i <= length; i++)
        {
            int cx = x + (int)Math.Round((double)dx * i / steps);
            int cy = y + (int)Math.Round((double)dy * i / steps);
            if (Math.Abs(cx - tx) <= 1 && Math.Abs(cy - ty) <= 1)
                return true;
        }
        return false;
    }

    private static bool OnLine(int x, int y, int aimX, int aimY, int tx, int ty, int length)
    {
        int dx = aimX - x, dy = aimY - y;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0)
            return false;
        for (int i = 1; i <= length; i++)
            if (x + (int)Math.Round((double)dx * i / steps) == tx &&
                y + (int)Math.Round((double)dy * i / steps) == ty)
                return true;
        return false;
    }

    // The pirates' bombs miss a player of higher battle power: 2% more often for each point
    // of it, 20% at most
    private const int MaxResistPercent = 20;

    private static bool Resists(Client caster, Client target, MagicType spell)
    {
        if (spell.Sort is not (MagicSort.ScurvyBomb or MagicSort.GaleBomb))
            return false;
        int gap = (int)Attributes.BattlePower(target.Character) - (int)Attributes.BattlePower(caster.Character);
        return gap > 0 && Random.Shared.Next(100) < Math.Min(MaxResistPercent, gap * 2);
    }

    // On the target's queue
    private static async Task FatigueAsync(Client caster, Client target, MagicType spell)
    {
        var character = target.Character;
        if (character == null || target.Life.Dead)
            return;
        var now = DateTime.UtcNow;
        int extra = FatigueStamina[Math.Min(spell.Level, FatigueStamina.Length - 1)];
        target.Effects.Set(StatusFlags.Fatigue, now + TimeSpan.FromSeconds(spell.StepSeconds), now, extra);
        await Pking.SendStatusAsync(target);
        LogEvents.For(typeof(Casting), LogEvents.StatusStarted).Information(
            "{Name} got status 0x{Status:X} for {Seconds}s from {Caster}'s {MagicName}",
            character.Name, StatusFlags.Fatigue, spell.StepSeconds, caster.Character?.Name, spell.Name);
    }

    // Spells with power from 30000 on hit like the weapon, by that percentage; others are
    // magic and miss when the spell's percent says so
    private static uint AgainstMonster(Client client, Stats stats, MagicType spell, Monster monster, DateTime now)
    {
        var type = monster.Type;
        int level = client.Character.Level;
        if (spell.Sort == MagicSort.DecLife)
            return spell.IsPassive
                ? Math.Max(ShareOf(monster.Health, spell), AgainstMonster(client, stats, Swing(spell), monster, now))
                : ShareOf(monster.Health, spell);
        if (!spell.IsPercent)
            return Random.Shared.Next(100) < spell.Percent
                ? Damage.ApplyCritical(Damage.Magic(stats.MagicDamage, spell.Power, level, type.Level),
                    stats.SkillCriticalStrike, 0, 2.0, Random.Shared)
                : 0;
        uint damage = stats.Bow
            ? Damage.Archery(stats.MinDamage, stats.MaxDamage, level, type.Level, type.Dodge, Random.Shared)
            : Damage.Melee(stats.MinDamage, stats.MaxDamage, level, type.Level, type.Defense, Random.Shared);
        damage = Buffs.AgainstMonster(client.Effects, (uint)Math.Max(1, damage * (ulong)spell.PowerPercent / 100), now);
        return Damage.ApplyCritical(damage, stats.CriticalStrike, 0, 1.5, Random.Shared);
    }

    // A goal has no defense or dodge
    private static uint AgainstGoal(Client client, Stats stats, MagicType spell, Npc goal, DateTime now)
    {
        int level = client.Character.Level;
        if (spell.Sort == MagicSort.DecLife)
        {
            uint life = goal.IsGuildWarTarget ? Social.GuildWar.LifeOf(goal) : Training.TrainingGround.LifeOf(goal);
            return spell.IsPassive
                ? Math.Max(ShareOf(life, spell), AgainstGoal(client, stats, Swing(spell), goal, now))
                : ShareOf(life, spell);
        }
        if (!spell.IsPercent)
            return Random.Shared.Next(100) < spell.Percent
                ? Damage.Magic(stats.MagicDamage, spell.Power, level, goal.Level) : 0;
        uint damage = stats.Bow
            ? Damage.Archery(stats.MinDamage, stats.MaxDamage, level, goal.Level, 0, Random.Shared)
            : Damage.Melee(stats.MinDamage, stats.MaxDamage, level, goal.Level, 0, Random.Shared);
        return Buffs.AgainstMonster(client.Effects, (uint)Math.Max(1, damage * (ulong)spell.PowerPercent / 100), now);
    }

    private static uint AgainstPlayer(Client client, Stats stats, MagicType spell, Client target, DateTime now)
    {
        var targetStats = Stats.Of(target);
        if (spell.Sort == MagicSort.DecLife)
            return spell.IsPassive
                ? Math.Max(ShareOf(target.Character.HealthPoints, spell), AgainstPlayer(client, stats, Swing(spell), target, now))
                : ShareOf(target.Character.HealthPoints, spell);
        if (!spell.IsPercent)
        {
            if (Random.Shared.Next(100) >= spell.Percent)
                return 0;
            int mdef = Damage.PenetratedMagicDefense(targetStats.MagicDefense, stats.Penetration);
            uint dmg = targetStats.Taken(Damage.PlayerMagic(stats.MagicDamage, spell.Power, mdef));
            return Damage.ApplyCritical(dmg, stats.SkillCriticalStrike, targetStats.Immunity, 2.0, Random.Shared);
        }
        // Whirlwind Kick reaches flyers, as the client's description says
        if (!stats.Bow && spell.Sort != MagicSort.WhirlwindKick && Buffs.Flying(target.Effects, now))
            return 0;
        int attack = Damage.Roll(stats.MinDamage, stats.MaxDamage, Random.Shared) * AgainstPlayersPercent(spell) / 100;
        attack = Buffs.AgainstPlayer(client.Effects, attack, now);
        uint phys = targetStats.Taken(stats.Bow
            ? Damage.PlayerArchery(attack, targetStats.Dodge)
            : Damage.PlayerMelee(attack, Buffs.Defense(target.Effects, targetStats.Defense, now)));
        phys = Damage.ApplyCritical(phys, stats.CriticalStrike, targetStats.Immunity, 1.5, Random.Shared);
        return Damage.ApplyBlock(phys, targetStats.Block, Random.Shared);
    }

    private static int AgainstPlayersPercent(MagicType spell) => spell.Sort switch
    {
        MagicSort.CannonBarrage => CannonAgainstPlayers,
        MagicSort.BlackbeardsRage => BlackbeardAgainstPlayers[Math.Min(spell.Level, BlackbeardAgainstPlayers.Length - 1)],
        _ => spell.PowerPercent,
    };

    // Gaping Wounds goes off with a swing, so never hits for less than that swing would
    private static MagicType Swing(MagicType spell) =>
        spell with { Sort = MagicSort.Attack, Power = MagicType.PercentBase + 100 };

    // Cruel Shade and Gaping Wounds take their power's percentage of the target's life left
    private static uint ShareOf(uint health, MagicType spell) =>
        (uint)Math.Max(1, (ulong)health * (uint)Math.Max(0, spell.PowerPercent) / 100);

}
