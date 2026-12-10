using Content.Shared.Random.Helpers;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Standing;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Confusion;

/// <summary>
/// Перенаправляет шаги при смятении по правилам SS13, не добавляя физических импульсов.
/// </summary>
public sealed partial class ConfusionSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private EntityQuery<StatusEffectContainerComponent> _statusContainerQuery = default!;
    [Dependency] private EntityQuery<StatusEffectComponent> _statusEffectQuery = default!;
    [Dependency] private EntityQuery<ConfusionStatusEffectComponent> _confusionEffectQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ConfusionStatusEffectComponent, StatusEffectAppliedEvent>(OnApplied);
        SubscribeLocalEvent<ConfusionStatusEffectComponent, StatusEffectRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<ConfusedComponent, ConfusionMovementInputEvent>(OnMovementInput);
        InitializeSources();
    }

    private void OnApplied(Entity<ConfusionStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        EnsureComp<ConfusedComponent>(args.Target);
    }

    private void OnRemoved(Entity<ConfusionStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (!_status.HasEffectComp<ConfusionStatusEffectComponent>(args.Target))
            RemComp<ConfusedComponent>(args.Target);
    }

    private void OnMovementInput(Entity<ConfusedComponent> ent, ref ConfusionMovementInputEvent args)
    {
        if (args.Movement == System.Numerics.Vector2.Zero || args.Speed <= 0f)
            return;

        if (_timing.InSimulation && _timing.CurTime >= ent.Comp.NextDirectionChange)
        {
            var remaining = GetStrength(ent);
            var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
            var rotation = Angle.Zero;

            // В BYOND время задано в децисекундах: 30 секунд дают 45% на поворот вбок
            // и затем отдельную проверку 22,5% на диагональ. После 40 секунд шаг полностью случаен.
            if (remaining > 40 && (!TryComp<StandingStateComponent>(ent, out var standing) || standing.Standing))
                rotation = Angle.FromDegrees(random.Next(8) * 45);
            else if (random.NextDouble() < remaining * 0.015)
                rotation = Angle.FromDegrees(random.Next(2) == 0 ? 90 : -90);
            else if (random.NextDouble() < remaining * 0.0075)
                rotation = Angle.FromDegrees(random.Next(2) == 0 ? 45 : -45);

            ent.Comp.Rotation = rotation;
            // Доля тика во вводе не должна удлинять шаг при коротком нажатии клавиши.
            ent.Comp.NextDirectionChange = _timing.CurTime + TimeSpan.FromSeconds(1 / args.Speed);
            Dirty(ent);
        }

        args.Movement = ent.Comp.Rotation.RotateVec(args.Movement);
    }

    /// <summary>
    /// Возвращает наибольшую силу действующих источников с учётом их порогов и ограничений.
    /// Сила выражена в секундах смятения, как в SS13.
    /// </summary>
    public double GetStrength(EntityUid target)
    {
        if (!_statusContainerQuery.TryComp(target, out var container) || container.ActiveStatusEffects == null)
            return 0;

        var strength = 0d;
        foreach (var effect in container.ActiveStatusEffects.ContainedEntities)
        {
            if (!_confusionEffectQuery.TryComp(effect, out var confusion) ||
                !_statusEffectQuery.TryComp(effect, out var status) || !status.Applied)
                continue;

            var remaining = status.EndEffectTime is { } end
                ? (end - _timing.CurTime - confusion.Threshold).TotalSeconds
                : double.PositiveInfinity;
            if (confusion.MaxStrength is { } maximum)
                remaining = Math.Min(remaining, maximum.TotalSeconds);

            strength = Math.Max(strength, remaining);
        }

        return strength;
    }
}
