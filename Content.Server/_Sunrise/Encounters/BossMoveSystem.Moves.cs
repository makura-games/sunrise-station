using System.Numerics;
using Content.Server._Sunrise.Encounters.Moves;
using Content.Shared._Sunrise.Encounters;
using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ActiveBoss = Robust.Shared.GameObjects.Entity<
    Content.Server._Sunrise.Encounters.ActiveBossMovesComponent,
    Content.Server._Sunrise.Encounters.BossMovesComponent,
    Content.Server._Sunrise.Encounters.BossEncounterComponent>;

namespace Content.Server._Sunrise.Encounters;

public sealed partial class BossMoveSystem
{
    /// <summary>
    /// Выполняет очередную стадию приёма.
    /// </summary>
    /// <returns>Через сколько наступит следующая стадия. Пусто, если приём закончен.</returns>
    private TimeSpan? RunStage(ActiveBoss boss, BossMoveFrame frame)
    {
        return frame.Entry.Move switch
        {
            TileAttackMove move => RunTileAttack(boss, frame, move),
            BlinkMove move => RunBlink(boss, frame, move),
            ChaserMove move => RunChasers(boss, frame, move),
            SwoopMove move => RunSwoop(boss, frame, move),
            SeriesMove move => RunSeries(boss, frame, move),
            RandomMove move => RunRandom(boss, frame, move),
            _ => throw new NotImplementedException($"Unknown boss move {frame.Entry.Move.GetType()}"),
        };
    }

    private TimeSpan? RunTileAttack(ActiveBoss boss, BossMoveFrame frame, TileAttackMove move)
    {
        if (GetTarget(boss, frame) is { } target)
            Attack(boss, Transform(move.AtTarget ? target : boss.Owner).Coordinates, target, move.Attack);

        return null;
    }

    private TimeSpan? RunBlink(ActiveBoss boss, BossMoveFrame frame, BlinkMove move)
    {
        switch (frame.Stage++)
        {
            case 0:
                if (GetTarget(boss, frame) is not { } target)
                    return null;

                var wanted = _transform.GetMapCoordinates(target);
                if (!_encounter.TryFindFreeTile((boss, boss.Comp3), wanted, out frame.Place))
                    return null;

                frame.Stance = BossStance.Resting;
                Attack(boss, Transform(boss).Coordinates, target, move.Attack);
                Attack(boss, frame.Place, target, move.Attack);
                return move.Windup;

            case 1:
                frame.Stance = BossStance.Phased;
                frame.Visual = BossVisualState.Phased;
                return move.FadeTime;

            case 2:
                MoveTo(boss, frame.Place);
                return move.AppearTime;

            default:
                return null;
        }
    }

    private TimeSpan? RunChasers(ActiveBoss boss, BossMoveFrame frame, ChaserMove move)
    {
        if (GetTarget(boss, frame) is not { } first)
            return null;

        var (uid, active, _, encounter) = boss;
        var targets = encounter.Targets;
        var start = targets.IndexOf(first);
        var count = Math.Min(move.Count + (int) (move.CountPerExtraTarget * (targets.Count - 1)), move.MaxCount);

        for (var i = 0; i < count; i++)
        {
            var index = active.ChasersStarted++;
            var target = targets[(start + index) % targets.Count];
            _chaser.TryStart(uid, Transform(uid).Coordinates, target, move.Chaser, active.Rage, index / targets.Count);
        }

        return null;
    }

    private TimeSpan? RunSwoop(ActiveBoss boss, BossMoveFrame frame, SwoopMove move)
    {
        switch (frame.Stage)
        {
            case 0:
                frame.Stage++;
                frame.Stance = BossStance.Resting;
                frame.Visual = BossVisualState.Lifting;
                frame.Place = Transform(boss).Coordinates;
                return move.LiftTime;

            case 1:
                frame.Stage++;
                frame.Stance = BossStance.Phased;
                frame.Visual = BossVisualState.Phased;
                return move.ClimbTime;

            case 2:
                frame.Stage++;
                var distance = GetTarget(boss, frame) is { } target ? GetDistance(boss, target) : 0f;
                frame.FlightLeft = TimeSpan.FromSeconds(Math.Clamp(
                    distance / move.Speed,
                    move.MinFlyTime.TotalSeconds,
                    move.MaxFlyTime.TotalSeconds));
                return TimeSpan.Zero;

            case 3:
                if (frame.FlightLeft > TimeSpan.Zero)
                    return Glide(boss, frame);

                frame.Stage++;
                return Land(boss, frame, move);

            case 4:
                frame.Stage++;
                frame.Stance = BossStance.Resting;
                frame.Visual = BossVisualState.Normal;
                return move.RecoveryTime;

            default:
                return null;
        }
    }

    /// <summary>
    /// Сдвигает босса на один тик полёта так, чтобы к концу полёта он оказался над целью, где бы та ни была.
    /// </summary>
    private TimeSpan Glide(ActiveBoss boss, BossMoveFrame frame)
    {
        var step = _timing.TickPeriod < frame.FlightLeft ? _timing.TickPeriod : frame.FlightLeft;
        var from = _transform.GetMapCoordinates(boss);
        var to = GetTarget(boss, frame) is { } target ? _transform.GetMapCoordinates(target) : from;
        if (to.MapId == from.MapId)
        {
            var position = Vector2.Lerp(from.Position, to.Position, (float) (step / frame.FlightLeft));
            _transform.SetMapCoordinates(boss, new MapCoordinates(position, from.MapId));
        }

        frame.FlightLeft -= step;
        return step;
    }

    /// <returns>Через сколько посадочная атака ударит, а босс коснётся земли.</returns>
    private TimeSpan Land(ActiveBoss boss, BossMoveFrame frame, SwoopMove move)
    {
        var attack = ProtoMan.Index(move.Attack);
        var target = GetTarget(boss, frame);
        var wanted = _transform.GetMapCoordinates(target ?? boss.Owner);

        // Некуда сесть у цели — босс возвращается туда, откуда взлетел.
        if (_encounter.TryFindFreeTile((boss, boss.Comp3), wanted, out var place, move.Clearance, attack.Destroys))
            frame.Place = place;

        MoveTo(boss, frame.Place);
        Attack(boss, frame.Place, target, move.Attack);
        return attack.Delay + attack.Windup;
    }

    private TimeSpan? RunSeries(ActiveBoss boss, BossMoveFrame frame, SeriesMove move)
    {
        if (frame.Stage == 0)
        {
            frame.Stage++;
            frame.Count = (move.Count ?? move.Moves.Count) + (int) (move.CountPerRage * boss.Comp1.Rage);
            frame.Stance = move.Root ? BossStance.Rooted : BossStance.Free;
            _audio.PlayPvs(move.Sound, boss);

            if (move.Windup > TimeSpan.Zero)
            {
                frame.Visual = BossVisualState.Charging;
                return move.Windup;
            }
        }

        frame.Visual = BossVisualState.Normal;

        while (frame.Index < frame.Count && move.Moves.Count > 0)
        {
            if (GetTarget(boss, frame) is not { } target || GetDistance(boss, target) <= move.StopRange)
                return null;

            var entry = move.Moves[frame.Index++ % move.Moves.Count];
            if (!TryPush(boss, entry, target, frame.Next))
                continue;

            // После последнего приёма ждать нечего, кроме его конца.
            return frame.Index < frame.Count ? move.Interval : TimeSpan.Zero;
        }

        return null;
    }

    private TimeSpan? RunRandom(ActiveBoss boss, BossMoveFrame frame, RandomMove move)
    {
        // Второй раз сюда попадают, когда выбранный приём уже закончился.
        if (frame.Stage++ > 0 || GetTarget(boss, frame) is not { } mainTarget)
            return null;

        BossMoveEntry? chosen = null;
        var chosenTarget = mainTarget;
        var total = 0f;
        foreach (var option in move.Options)
        {
            var target = PickTarget(boss, option, mainTarget);
            var weight = GetChance(boss, option);
            if (weight <= 0f || !CanUse(boss, option, target))
                continue;

            // Каждый вариант вытесняет выбранный раньше со своей долей от накопленного веса.
            total += weight;
            if (_random.NextFloat() * total >= weight)
                continue;

            chosen = option;
            chosenTarget = target;
        }

        if (chosen == null)
            return null;

        Push(boss, chosen, chosenTarget, frame.Next);
        return TimeSpan.Zero;
    }

    private void Attack(
        ActiveBoss boss,
        EntityCoordinates origin,
        EntityUid? target,
        ProtoId<TileAttackPrototype> attack)
    {
        _tileAttack.TryStart(boss, origin, target, attack, boss.Comp1.Rage, Math.Max(boss.Comp3.Targets.Count - 1, 0));
    }

    private void MoveTo(ActiveBoss boss, EntityCoordinates place)
    {
        // Сетка могла исчезнуть, пока босс был в пути.
        if (_transform.IsValid(place))
            _transform.SetCoordinates(boss, place);
    }
}
