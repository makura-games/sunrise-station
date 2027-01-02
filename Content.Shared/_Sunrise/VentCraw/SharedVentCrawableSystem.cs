using System.Numerics;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Eye;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Content.Shared.Tools.Components;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.VentCraw;

/// <summary>Общая симуляция движения и ограничения пассажира вентиляции.</summary>
public abstract partial class SharedVentCrawableSystem : EntitySystem
{
    [Dependency] private SharedVentTubeSystem _tubes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int MaxTransitions = 16;
    private static readonly TimeSpan TurnWindow = TimeSpan.FromMilliseconds(300);

    [SubscribeLocalEvent]
    private void OnGetMask(Entity<BeingVentCrawComponent> ent, ref GetVisMaskEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.VisibilityMask |= (int) VisibilityFlags.Subfloor;
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<BeingVentCrawComponent> ent, ref ComponentStartup args)
    {
        OnVisibilityChanged(ent.Owner, true);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<BeingVentCrawComponent> ent, ref ComponentShutdown args)
    {
        OnVisibilityChanged(ent.Owner, false);
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<BeingVentCrawComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    [SubscribeLocalEvent]
    private void OnPickup(Entity<BeingVentCrawComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    [SubscribeLocalEvent]
    private void OnThrow(Entity<BeingVentCrawComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    [SubscribeLocalEvent]
    private void OnAttack(Entity<BeingVentCrawComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    [SubscribeLocalEvent]
    private void OnChangeDirection(Entity<BeingVentCrawComponent> ent, ref ChangeDirectionAttemptEvent args) => args.Cancel();

    [SubscribeLocalEvent]
    private void OnInteract(Entity<BeingVentCrawComponent> ent, ref InteractionAttemptEvent args) => args.Cancelled = true;

    [SubscribeLocalEvent]
    private void OnPull(Entity<BeingVentCrawComponent> ent, ref PullAttemptEvent args) => args.Cancelled = true;

    [SubscribeLocalEvent]
    private void OnMoveInput(Entity<VentCrawHolderComponent> ent, ref MoveInputEvent args)
    {
        // HandleDirChange рассылает событие и до изменения кнопок. Учитываем только новое состояние.
        var buttons = args.Entity.Comp.HeldMoveButtons & MoveButtons.AnyDirection;
        var previous = args.OldMovement & MoveButtons.AnyDirection;
        if (_timing.ApplyingState || buttons == previous)
            return;

        if (buttons == MoveButtons.None)
        {
            ent.Comp.Turn = PipeDirection.None;
        }
        else
        {
            var pressed = buttons & ~previous;
            if (pressed == MoveButtons.None)
                return;

            ent.Comp.Turn = GetDirections(pressed, args.Entity.Comp.RelativeRotation);
            ent.Comp.TurnUntil = _timing.CurTime + TurnWindow;
            ent.Comp.Stopped = false;
        }

        Dirty(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<VentCrawHolderComponent, InputMoverComponent>();
        var end = _timing.CurTime + TimeSpan.FromSeconds(frameTime);
        while (query.MoveNext(out var uid, out var holder, out var mover))
        {
            if (holder.Exiting || !ShouldSimulate(uid))
                continue;

            Simulate((uid, holder), GetDirections(mover.HeldMoveButtons, mover.RelativeRotation), _timing.CurTime, end);
        }
    }

    /// <summary>Обновляет видимость при входе и выходе пассажира.</summary>
    protected abstract void OnVisibilityChanged(EntityUid uid, bool visible);

    /// <summary>Клиент предсказывает только держатель своего персонажа.</summary>
    protected virtual bool ShouldSimulate(EntityUid uid) => true;

    /// <summary>Высадка и звук выполняются только на сервере.</summary>
    protected virtual void Exit(Entity<VentCrawHolderComponent> ent) { }

    /// <summary>Уведомляет сервер о завершении перехода.</summary>
    protected virtual void OnArrived(Entity<VentCrawHolderComponent> ent) { }

    private void Simulate(Entity<VentCrawHolderComponent> ent, PipeDirection held, TimeSpan now, TimeSpan end)
    {
        var holder = ent.Comp;
        var duration = TimeSpan.FromSeconds(Math.Max(0f, holder.Speed));

        // У каждого держателя свой интервал. Граница сегмента может лежать внутри тика.
        for (var i = 0; i < MaxTransitions && now < end; i++)
        {
            if (!_tubes.TryGetCurrent(holder, out var current))
            {
                Exit(ent);
                return;
            }

            if (holder.Turn != PipeDirection.None && now >= holder.TurnUntil)
            {
                holder.Turn = PipeDirection.None;
                Dirty(ent);
            }

            if (holder.NextTube == null)
            {
                if (held == PipeDirection.None || holder.Stopped || !TryStart(ent, current, held, now))
                    return;
            }

            var origin = Transform(current.Tube).Coordinates;
            var arrival = holder.Started + duration;
            if (holder.NextTube is not { } target || !TryComp(target, out TransformComponent? destination) ||
                !destination.Anchored || destination.ParentUid != origin.EntityId)
            {
                Stop(ent);
                return;
            }

            if (duration > TimeSpan.Zero && end < arrival)
            {
                var progress = (float) Math.Clamp((end - holder.Started) / duration, 0, 1);
                var position = Vector2.Lerp(origin.Position, destination.LocalPosition, progress);
                _transform.SetLocalPosition(ent.Owner, position);
                return;
            }

            // Сеть могла измениться между нажатием и прибытием. Не подменяем цель на лету.
            if (!_tubes.TryGetNext(current, holder.Direction, out var next) ||
                next.Tube.Owner != target || next.Layer != holder.NextLayer)
            {
                Stop(ent);
                return;
            }

            now = arrival;
            _transform.SetLocalPosition(ent.Owner, destination.LocalPosition);
            holder.CurrentTube = target;
            holder.Layer = next.Layer;
            holder.Inlet = next.Inlet;
            holder.NextTube = null;
            Dirty(ent);

            if (HasComp<VentCrawEntryComponent>(target) && !IsWelded(target))
            {
                holder.Stopped = true;
                Exit(ent);
                return;
            }

            OnArrived(ent);
        }
    }

    private bool TryStart(Entity<VentCrawHolderComponent> ent, VentCrawPort current, PipeDirection held, TimeSpan now)
    {
        var holder = ent.Comp;
        var direction = SharedVentTubeSystem.SelectDirection(SharedVentTubeSystem.GetLinks(current), holder.Direction, held, holder.Turn);
        if (direction == PipeDirection.None)
        {
            // Выход через открытый конец требует явного нажатия в его сторону.
            if (holder.Turn != PipeDirection.None &&
                (SharedVentTubeSystem.Directions(current.Tube.Comp.Ports, holder.Layer) & holder.Turn) != 0 &&
                !IsWelded(current.Tube))
                Exit(ent);

            return false;
        }

        if (!_tubes.TryGetNext(current, direction, out var next))
            return false;

        if (direction == holder.Turn)
            holder.Turn = PipeDirection.None;
        holder.Direction = direction;
        holder.NextTube = next.Tube.Owner;
        holder.NextLayer = next.Layer;
        holder.Started = now;
        Dirty(ent);
        return true;
    }

    private void Stop(Entity<VentCrawHolderComponent> ent)
    {
        ent.Comp.NextTube = null;
        ent.Comp.Turn = PipeDirection.None;
        ent.Comp.Stopped = true;
        _transform.SetLocalPosition(ent.Owner, Transform(ent.Comp.CurrentTube).LocalPosition);
        Dirty(ent);
    }

    private static PipeDirection GetDirections(MoveButtons buttons, Angle rotation)
    {
        var directions = PipeDirection.None;
        if ((buttons & MoveButtons.Up) != 0)
            directions |= PipeDirection.North;
        if ((buttons & MoveButtons.Down) != 0)
            directions |= PipeDirection.South;
        if ((buttons & MoveButtons.Right) != 0)
            directions |= PipeDirection.East;
        if ((buttons & MoveButtons.Left) != 0)
            directions |= PipeDirection.West;

        return rotation == Angle.Zero ? directions : directions.RotatePipeDirection(rotation);
    }

    private bool IsWelded(EntityUid uid) => TryComp<WeldableComponent>(uid, out var weldable) && weldable.IsWelded;
}
